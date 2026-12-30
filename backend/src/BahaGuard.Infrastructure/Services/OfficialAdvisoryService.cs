using System.Xml.Linq;
using BahaGuard.Application.DTOs;
using BahaGuard.Application.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace BahaGuard.Infrastructure.Services;

/// <summary>
/// Aggregates official Philippine government disaster advisories (PAGASA, NDRRMC, PHIVOLCS, MMDA, BFP, MGB)
/// from both live persisted OfficialAgency incidents and cached public Google News agency RSS queries.
/// </summary>
public class OfficialAdvisoryService(
    IBahaGuardDbContext dbContext,
    HttpClient httpClient,
    ILogger<OfficialAdvisoryService> logger) : IOfficialAdvisoryService
{
    private static readonly TimeSpan FeedCacheTtl = TimeSpan.FromMinutes(5);
    private static readonly SemaphoreSlim CacheLock = new(1, 1);
    private static DateTimeOffset _cachedFeedAt = DateTimeOffset.MinValue;
    private static IReadOnlyList<OfficialAdvisoryDto> _cachedFeedItems = [];

    private const string OfficialAgencyRssUrl =
        "https://news.google.com/rss/search?q=(PAGASA+OR+NDRRMC+OR+PHIVOLCS+OR+MMDA+OR+BFP)+(advisory+OR+bulletin+OR+warning+OR+typhoon+OR+flood+OR+earthquake)+Philippines&hl=en-PH&gl=PH&ceid=PH:en";

    private static readonly string[] OfficialKeywords =
        ["pagasa", "ndrrmc", "phivolcs", "mmda", "bfp", "mgb", "dost", "ocd", "lgu", "pna", "pia"];

    public async Task<IReadOnlyList<OfficialAdvisoryDto>> GetOfficialAdvisoriesAsync(
        int limit = 10,
        CancellationToken cancellationToken = default)
    {
        var effectiveLimit = Math.Clamp(limit, 1, 30);
        var now = DateTimeOffset.UtcNow;

        // 1. Live active OfficialAgency incidents already persisted in SQL Server
        var dbReports = await dbContext.FloodReports
            .AsNoTracking()
            .Where(r => r.Status == "Active" && r.ExpiresAt > now && r.SourceTier == "OfficialAgency")
            .OrderByDescending(r => r.CreatedAt)
            .Take(effectiveLimit)
            .ToListAsync(cancellationToken);

        var dbAdvisories = dbReports.Select(r => new OfficialAdvisoryDto(
            Id: $"incident-{r.Id:N}",
            Agency: string.IsNullOrWhiteSpace(r.SourceName) ? (r.ReporterAlias ?? "Official Agency") : r.SourceName,
            Category: r.HazardType,
            Severity: r.SeverityLevel,
            Title: string.IsNullOrWhiteSpace(r.ExtractedLocationName)
                ? $"{r.HazardType} Advisory — {r.City}"
                : $"{r.HazardType} Advisory — {r.ExtractedLocationName}, {r.City}",
            Summary: r.RawDescription,
            PublishedAtUtc: r.CreatedAt,
            SourceUrl: r.SourceUrl,
            LinkedIncidentId: r.Id,
            Latitude: r.Coordinates.Y,
            Longitude: r.Coordinates.X)).ToList();

        // 2. Cached live RSS advisories from official PH agencies
        var rssAdvisories = await GetCachedOfficialFeedAsync(cancellationToken);

        return dbAdvisories
            .Concat(rssAdvisories)
            .DistinctBy(a => a.Title.Trim().ToLowerInvariant())
            .OrderByDescending(a => a.PublishedAtUtc)
            .Take(effectiveLimit)
            .ToList();
    }

    private async Task<IReadOnlyList<OfficialAdvisoryDto>> GetCachedOfficialFeedAsync(CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        if (_cachedFeedItems.Count > 0 && (now - _cachedFeedAt) < FeedCacheTtl)
        {
            return _cachedFeedItems;
        }

        await CacheLock.WaitAsync(cancellationToken);
        try
        {
            now = DateTimeOffset.UtcNow;
            if (_cachedFeedItems.Count > 0 && (now - _cachedFeedAt) < FeedCacheTtl)
            {
                return _cachedFeedItems;
            }

            using var response = await httpClient.GetAsync(OfficialAgencyRssUrl, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return _cachedFeedItems;
            }

            var xml = await response.Content.ReadAsStringAsync(cancellationToken);
            var parsed = ParseOfficialRss(xml, now);
            _cachedFeedItems = parsed;
            _cachedFeedAt = now;
            return _cachedFeedItems;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not refresh external official PH advisory RSS feed; using DB/cache.");
            return _cachedFeedItems;
        }
        finally
        {
            CacheLock.Release();
        }
    }

    public static IReadOnlyList<OfficialAdvisoryDto> ParseOfficialRss(string xml, DateTimeOffset now)
    {
        try
        {
            var doc = XDocument.Parse(xml);
            var items = doc.Descendants("item").Take(15);
            var results = new List<OfficialAdvisoryDto>();

            foreach (var item in items)
            {
                var title = item.Element("title")?.Value?.Trim();
                if (string.IsNullOrWhiteSpace(title)) continue;

                var lower = title.ToLowerInvariant();
                if (!OfficialKeywords.Any(k => lower.Contains(k))) continue;

                var link = item.Element("link")?.Value?.Trim();
                var source = item.Element("source")?.Value?.Trim() ?? DetectAgency(lower);
                var pubRaw = item.Element("pubDate")?.Value;
                var published = DateTimeOffset.TryParse(pubRaw, out var dt) ? dt.ToUniversalTime() : now;

                var category = DetectCategory(lower);
                var severity = lower.Contains("red") || lower.Contains("signal no.") || lower.Contains("critical") || lower.Contains("tsunami")
                    ? "Critical"
                    : lower.Contains("orange") || lower.Contains("warning") || lower.Contains("alarm")
                        ? "High"
                        : "Moderate";

                results.Add(new OfficialAdvisoryDto(
                    Id: $"rss-{Math.Abs(title.GetHashCode(StringComparison.OrdinalIgnoreCase))}",
                    Agency: source,
                    Category: category,
                    Severity: severity,
                    Title: title,
                    Summary: $"{source} public advisory",
                    PublishedAtUtc: published,
                    SourceUrl: link));
            }

            return results;
        }
        catch
        {
            return [];
        }
    }

    private static string DetectAgency(string lowerTitle)
    {
        if (lowerTitle.Contains("pagasa")) return "DOST-PAGASA";
        if (lowerTitle.Contains("phivolcs")) return "DOST-PHIVOLCS";
        if (lowerTitle.Contains("ndrrmc")) return "NDRRMC";
        if (lowerTitle.Contains("mmda")) return "MMDA";
        if (lowerTitle.Contains("bfp")) return "BFP";
        if (lowerTitle.Contains("mgb")) return "DENR-MGB";
        return "PH Official Agency";
    }

    private static string DetectCategory(string lowerTitle)
    {
        if (lowerTitle.Contains("quake") || lowerTitle.Contains("lindol") || lowerTitle.Contains("phivolcs") || lowerTitle.Contains("volcano")) return "Earthquake";
        if (lowerTitle.Contains("fire") || lowerTitle.Contains("sunog") || lowerTitle.Contains("bfp")) return "Fire";
        if (lowerTitle.Contains("landslide") || lowerTitle.Contains("mgb")) return "Landslide";
        if (lowerTitle.Contains("typhoon") || lowerTitle.Contains("storm") || lowerTitle.Contains("rainfall") || lowerTitle.Contains("pagasa")) return "Weather";
        return "Flood";
    }
}
