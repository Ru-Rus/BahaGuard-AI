using BahaGuard.Application.DTOs;
using BahaGuard.Application.Interfaces;
using BahaGuard.Domain.Entities;
using BahaGuard.Infrastructure.Data;
using BahaGuard.Infrastructure.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetTopologySuite;
using NetTopologySuite.Geometries;

namespace BahaGuard.Infrastructure.Services;

/// <summary>
/// Core Ingestion & Deduplication Service for Automated News & Official Weather/Traffic Feeds.
/// Solves crowdsourcing cold-start by converting public news and bulletins into verified map incidents.
/// Merges duplicate alerts within 250m to reinforce confidence scores instead of cluttering the live map.
/// </summary>
public class NewsAlertIngestionService : INewsAlertIngestionService
{
    private static readonly GeometryFactory Srid4326Factory =
        NtsGeometryServices.Instance.CreateGeometryFactory(srid: 4326);

    private readonly BahaGuardDbContext _dbContext;
    private readonly INewsFeedReader _feedReader;
    private readonly INewsFloodExtractor _floodExtractor;
    private readonly IFloodAlertNotifier? _alertNotifier;
    private readonly IAlertWebhookService? _alertWebhookService;
    private readonly NewsFeedOptions _options;
    private readonly ILogger<NewsAlertIngestionService> _logger;

    public NewsAlertIngestionService(
        BahaGuardDbContext dbContext,
        INewsFeedReader feedReader,
        INewsFloodExtractor floodExtractor,
        IOptions<NewsFeedOptions> options,
        ILogger<NewsAlertIngestionService> logger,
        IFloodAlertNotifier? alertNotifier = null,
        IAlertWebhookService? alertWebhookService = null)
    {
        _dbContext = dbContext;
        _feedReader = feedReader;
        _floodExtractor = floodExtractor;
        _alertNotifier = alertNotifier;
        _alertWebhookService = alertWebhookService;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<NewsIngestionResultDto> IngestLatestFeedsAsync(CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Starting automated news & official alert ingestion cycle...");

        var alertItems = await _feedReader.FetchLatestAlertsAsync(cancellationToken);
        int totalPolled = alertItems.Count;
        int detected = 0;
        int createdCount = 0;
        int mergedCount = 0;
        int skippedCount = 0;
        int filteredSourceCount = 0;
        int skippedAlreadyIngested = 0;

        var createdList = new List<FloodReportResponseDto>();
        var mergedList = new List<FloodReportResponseDto>();

        var trustedSources = _options.TrustedSources is { Count: > 0 }
            ? _options.TrustedSources
            : TrustedSourceRegistry.CreateDefaultSources();

        // Precompute hashes and batch-fetch existing ingested article hashes to avoid N+1 DB queries
        var itemHashes = alertItems.Select(ComputeArticleHash).ToList();
        var distinctHashes = itemHashes.Distinct().ToList();

        var existingHashes = distinctHashes.Count > 0
            ? (await _dbContext.IngestedArticles
                .AsNoTracking()
                .Where(a => distinctHashes.Contains(a.ArticleHash))
                .Select(a => a.ArticleHash)
                .ToListAsync(cancellationToken))
                .ToHashSet(StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < alertItems.Count; i++)
        {
            var item = alertItems[i];
            var articleHash = itemHashes[i];

            // 1. Article deduplication cache check (saves Gemini API quota on re-polls)
            if (existingHashes.Contains(articleHash))
            {
                skippedAlreadyIngested++;
                continue;
            }

            // 2. Strict credible/accredited source allowlist check
            var matchedSource = TrustedSourceRegistry.Match(item, trustedSources);
            if (_options.EnforceTrustedSourcesOnly && matchedSource == null)
            {
                filteredSourceCount++;
                _logger.LogDebug("Skipping unverified news item '{Title}' from source '{Source}' ({Link}).",
                    item.Title, item.Source, item.Link);
                continue;
            }

            existingHashes.Add(articleHash);

            var extracted = await _floodExtractor.ExtractFloodIncidentAsync(item, cancellationToken);
            if (extracted == null || !extracted.IsFloodIncident)
            {
                skippedCount++;
                _dbContext.IngestedArticles.Add(new IngestedArticle
                {
                    ArticleHash = articleHash,
                    Title = item.Title.Length > 300 ? item.Title[..300] : item.Title,
                    SourceName = matchedSource?.Name ?? item.Source,
                    SourceDomain = matchedSource?.Domain ?? TrustedSourceRegistry.ExtractNormalizedDomain(item.PublisherUrl ?? item.Link),
                    SourceTier = matchedSource?.Tier ?? "AccreditedNews",
                    SourceUrl = item.Link?.Length > 500 ? item.Link[..500] : item.Link,
                    PublishedAt = item.PublishedAt,
                    IngestedAt = DateTimeOffset.UtcNow,
                    WasAccepted = false
                });
                continue;
            }

            // Enrich extracted incident with authoritative source tier/domain from the verified registry
            if (matchedSource != null)
            {
                extracted = extracted with
                {
                    SourceTier = matchedSource.Tier,
                    SourceDomain = matchedSource.Domain,
                    SourceUrl = extracted.SourceUrl ?? item.Link
                };
            }

            detected++;

            var (reportDto, isMerged) = await SaveOrMergeIncidentAsync(extracted, cancellationToken);

            _dbContext.IngestedArticles.Add(new IngestedArticle
            {
                ArticleHash = articleHash,
                Title = item.Title.Length > 300 ? item.Title[..300] : item.Title,
                SourceName = matchedSource?.Name ?? extracted.Source,
                SourceDomain = extracted.SourceDomain ?? matchedSource?.Domain,
                SourceTier = extracted.SourceTier,
                SourceUrl = extracted.SourceUrl?.Length > 500 ? extracted.SourceUrl[..500] : extracted.SourceUrl,
                PublishedAt = item.PublishedAt,
                IngestedAt = DateTimeOffset.UtcNow,
                WasAccepted = true,
                LinkedReportId = reportDto.Id
            });

            if (isMerged)
            {
                mergedCount++;
                mergedList.Add(reportDto);
            }
            else
            {
                createdCount++;
                createdList.Add(reportDto);
            }
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "News Ingestion Complete: Polled={Total}, Detected={Detected}, Created={Created}, Merged={Merged}, SkippedNonHazard={Skipped}, FilteredSources={FilteredSources}, SkippedCached={Cached}",
            totalPolled, detected, createdCount, mergedCount, skippedCount, filteredSourceCount, skippedAlreadyIngested);

        return new NewsIngestionResultDto(
            TotalItemsPolled: totalPolled,
            FloodIncidentsDetected: detected,
            NewReportsCreated: createdCount,
            DuplicatesMerged: mergedCount,
            ItemsSkippedNonFlood: skippedCount,
            CreatedReports: createdList,
            MergedReports: mergedList,
            ProcessedAt: DateTimeOffset.UtcNow,
            ItemsSkippedUntrusted: filteredSourceCount,
            ItemsSkippedAlreadyIngested: skippedAlreadyIngested
        );
    }

    public IReadOnlyList<TrustedSourceDto> GetTrustedSources()
    {
        var sources = _options.TrustedSources is { Count: > 0 }
            ? _options.TrustedSources
            : TrustedSourceRegistry.CreateDefaultSources();

        return TrustedSourceRegistry.ToDtos(sources);
    }

    public static string ComputeArticleHash(NewsAlertItem item)
    {
        var key = !string.IsNullOrWhiteSpace(item.Link)
            ? item.Link.Trim().ToLowerInvariant()
            : $"{item.Source?.Trim().ToLowerInvariant()}|{item.Title?.Trim().ToLowerInvariant()}";

        var bytes = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(key));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    public async Task<FloodReportResponseDto?> IngestDirectAlertAsync(
        IngestAlertRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var item = new NewsAlertItem(
            Title: request.RawText,
            Description: request.RawText,
            Source: string.IsNullOrWhiteSpace(request.Source) ? "Official Emergency Advisory" : request.Source.Trim(),
            PublishedAt: DateTimeOffset.UtcNow,
            Link: request.SourceUrl
        );

        var extracted = await _floodExtractor.ExtractFloodIncidentAsync(item, cancellationToken);
        if (extracted == null || !extracted.IsFloodIncident)
        {
            // If fallback coordinates provided, create incident even if NLP didn't find specific landmark
            if (request.FallbackLatitude.HasValue && request.FallbackLongitude.HasValue)
            {
                extracted = new ExtractedNewsFloodDto(
                    IsFloodIncident: true,
                    LocationName: "Reported Flood Zone",
                    City: "Manila",
                    Barangay: null,
                    Latitude: request.FallbackLatitude.Value,
                    Longitude: request.FallbackLongitude.Value,
                    EstimatedDepthInches: 10,
                    DepthCategory: "HalfTire",
                    PassableMotorcycle: false,
                    PassableSedan: true,
                    PassableSuvJeepney: true,
                    ConfidenceScore: 0.90m,
                    Source: item.Source,
                    Summary: request.RawText
                );
            }
            else
            {
                return null;
            }
        }

        var (reportDto, _) = await SaveOrMergeIncidentAsync(extracted, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return reportDto;
    }

    public Task<IReadOnlyList<FloodReportResponseDto>> GetRecentOfficialAlertsAsync(
        int limit = 20,
        CancellationToken cancellationToken = default)
        => GetRecentOfficialAlertsAsync(limit, hazardType: null, sourceTier: null, cancellationToken);

    public async Task<IReadOnlyList<FloodReportResponseDto>> GetRecentOfficialAlertsAsync(
        int limit,
        string? hazardType,
        string? sourceTier,
        CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        var query = _dbContext.FloodReports
            .AsNoTracking()
            .Where(r => r.Status == "Active" && r.ExpiresAt > now);

        if (!string.IsNullOrWhiteSpace(sourceTier) &&
            !sourceTier.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            var normalizedTier = sourceTier.Trim();
            query = query.Where(r => r.SourceTier == normalizedTier);
        }
        else
        {
            query = query.Where(r =>
                r.SourceTier == "OfficialAgency" ||
                r.SourceTier == "AccreditedNews" ||
                (r.ReporterAlias != null && (
                    r.ReporterAlias.Contains("MMDA") ||
                    r.ReporterAlias.Contains("Official") ||
                    r.ReporterAlias.Contains("PAGASA") ||
                    r.ReporterAlias.Contains("PHIVOLCS") ||
                    r.ReporterAlias.Contains("BFP") ||
                    r.ReporterAlias.Contains("NDRRMC") ||
                    r.ReporterAlias.Contains("News") ||
                    r.ReporterAlias.Contains("Advisory") ||
                    r.ReporterAlias.Contains("Bulletin") ||
                    r.ReporterAlias.Contains("Disaster"))));
        }

        if (!string.IsNullOrWhiteSpace(hazardType) &&
            !hazardType.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            var normalizedHazard = FloodReport.NormalizeHazardType(hazardType);
            query = query.Where(r => r.HazardType == normalizedHazard);
        }

        var reports = await query
            .OrderByDescending(r => r.CreatedAt)
            .Take(limit)
            .ToListAsync(cancellationToken);

        return reports.Select(r => MapToDto(r, null)).ToList();
    }

    private async Task<(FloodReportResponseDto Report, bool IsMerged)> SaveOrMergeIncidentAsync(
        ExtractedNewsFloodDto incident,
        CancellationToken cancellationToken)
    {
        var deduplicationRadius = _options.DeduplicationRadiusMeters > 0 ? _options.DeduplicationRadiusMeters : 250.0;
        var now = DateTimeOffset.UtcNow;
        var normalizedHazard = FloodReport.NormalizeHazardType(incident.HazardType);
        var defaultLifetime = FloodReport.GetDefaultLifetime(normalizedHazard);

        // Bounding box pre-filter (~0.0035 degrees is ~380m around Manila)
        var deltaDeg = (deduplicationRadius / 111000.0) * 1.5;
        var minLat = incident.Latitude - deltaDeg;
        var maxLat = incident.Latitude + deltaDeg;
        var minLng = incident.Longitude - deltaDeg;
        var maxLng = incident.Longitude + deltaDeg;

        // Query active candidate reports of the SAME hazard type within bounding box (persisted + current batch Local)
        var persistedCandidates = await _dbContext.FloodReports
            .Where(r => r.Status == "Active" && r.ExpiresAt > now && r.HazardType == normalizedHazard)
            .Where(r => r.Coordinates.Y >= minLat && r.Coordinates.Y <= maxLat &&
                        r.Coordinates.X >= minLng && r.Coordinates.X <= maxLng)
            .ToListAsync(cancellationToken);

        var localCandidates = _dbContext.FloodReports.Local
            .Where(r => r.Status == "Active" && r.ExpiresAt > now && r.HazardType == normalizedHazard)
            .Where(r => r.Coordinates.Y >= minLat && r.Coordinates.Y <= maxLat &&
                        r.Coordinates.X >= minLng && r.Coordinates.X <= maxLng);

        var candidates = persistedCandidates
            .Concat(localCandidates)
            .DistinctBy(r => r.Id)
            .ToList();

        // Precise Haversine distance in meters (works identically on SQL Server & In-Memory unit tests)
        var matched = candidates
            .Select(r => new
            {
                Report = r,
                DistanceMeters = CalculateHaversineDistanceMeters(incident.Latitude, incident.Longitude, r.Coordinates.Y, r.Coordinates.X)
            })
            .Where(x => x.DistanceMeters <= deduplicationRadius)
            .OrderBy(x => x.DistanceMeters)
            .FirstOrDefault();

        if (matched != null)
        {
            var existingReport = matched.Report;
            // --- DUPLICATE MERGING & CORROBORATION ---
            _logger.LogInformation("Merging {HazardType} alert '{Source}' into existing active report {ReportId} (Distance: {Distance:F1}m)",
                normalizedHazard, incident.Source, existingReport.Id, matched.DistanceMeters);

            // Extend expiration to full hazard-specific lifetime from now
            existingReport.ExpiresAt = now.Add(defaultLifetime);
            existingReport.CorroborationCount++;
            existingReport.LastCorroboratedAt = now;

            // Reinforce AI confidence score up to 0.98
            existingReport.AiConfidenceScore = Math.Min(0.98m, existingReport.AiConfidenceScore + 0.15m);

            // Upgrade trust tier if an OfficialAgency corroborates a lower-tier report
            if (incident.SourceTier == "OfficialAgency" && existingReport.SourceTier != "OfficialAgency")
            {
                existingReport.SourceTier = "OfficialAgency";
                existingReport.SourceName = incident.Source;
                existingReport.SourceDomain ??= incident.SourceDomain;
                existingReport.SourceUrl ??= incident.SourceUrl;
            }

            // If official news reports deeper water, upgrade severity and passability
            if (incident.EstimatedDepthInches > existingReport.EstimatedDepthInches)
            {
                existingReport.EstimatedDepthInches = incident.EstimatedDepthInches;
                existingReport.DepthCategory = incident.DepthCategory;
                existingReport.PassableMotorcycle = incident.PassableMotorcycle;
                existingReport.PassableSedan = incident.PassableSedan;
                existingReport.PassableSuvJeepney = incident.PassableSuvJeepney;
            }

            if (SeverityRank(incident.SeverityLevel) > SeverityRank(existingReport.SeverityLevel))
            {
                existingReport.SeverityLevel = incident.SeverityLevel;
            }

            if (!string.IsNullOrWhiteSpace(incident.FireAlarmLevel))
            {
                existingReport.FireAlarmLevel = incident.FireAlarmLevel;
            }

            if (incident.Magnitude.HasValue && (!existingReport.Magnitude.HasValue || incident.Magnitude > existingReport.Magnitude))
            {
                existingReport.Magnitude = incident.Magnitude;
            }

            if (incident.IsRoadBlocked)
            {
                existingReport.IsRoadBlocked = true;
            }

            // Append corroboration note
            if (!existingReport.RawDescription.Contains(incident.Source))
            {
                existingReport.RawDescription = $"{existingReport.RawDescription}\n[Corroborated by {incident.Source}: {incident.Summary}]";
                if (existingReport.RawDescription.Length > 500)
                {
                    existingReport.RawDescription = existingReport.RawDescription[..500];
                }
            }

            // Recompute trending score & spike status after corroboration
            BahaGuard.Application.Services.TrendingScoreCalculator.Apply(existingReport, now);

            var mergedDto = MapToDto(existingReport, matched.DistanceMeters);

            if (_alertNotifier != null)
            {
                await _alertNotifier.BroadcastNewReportAsync(mergedDto, cancellationToken);
                if (existingReport.IsTrending)
                {
                    await _alertNotifier.BroadcastTrendingAlertAsync(mergedDto, cancellationToken);
                }
            }

            if (_alertWebhookService != null && existingReport.IsTrending)
            {
                await _alertWebhookService.NotifyIncidentAsync(mergedDto, "Trending Hotspot Alert", cancellationToken);
            }

            return (mergedDto, true);
        }

        // --- NEW INCIDENT CREATION ---
        var newReport = FloodReport.Create(
            rawDescription: incident.Summary.Length > 500 ? incident.Summary[..500] : incident.Summary,
            extractedLocationName: incident.LocationName,
            latitude: incident.Latitude,
            longitude: incident.Longitude,
            estimatedDepthInches: incident.EstimatedDepthInches,
            depthCategory: incident.DepthCategory,
            passableMotorcycle: incident.PassableMotorcycle,
            passableSedan: incident.PassableSedan,
            passableSuvJeepney: incident.PassableSuvJeepney,
            aiConfidenceScore: incident.ConfidenceScore,
            reporterAlias: incident.Source,
            barangay: incident.Barangay,
            city: incident.City,
            imageUrl: null,
            lifetime: defaultLifetime,
            hazardType: normalizedHazard,
            severityLevel: incident.SeverityLevel,
            fireAlarmLevel: incident.FireAlarmLevel,
            magnitude: incident.Magnitude,
            isRoadBlocked: incident.IsRoadBlocked,
            sourceTier: incident.SourceTier,
            sourceName: incident.Source,
            sourceDomain: incident.SourceDomain,
            sourceUrl: incident.SourceUrl
        );

        BahaGuard.Application.Services.TrendingScoreCalculator.Apply(newReport, now);

        _dbContext.FloodReports.Add(newReport);
        var createdDto = MapToDto(newReport, 0);

        if (_alertNotifier != null)
        {
            await _alertNotifier.BroadcastNewReportAsync(createdDto, cancellationToken);
            if (newReport.IsTrending)
            {
                await _alertNotifier.BroadcastTrendingAlertAsync(createdDto, cancellationToken);
            }
        }

        if (_alertWebhookService != null &&
            (newReport.IsTrending || string.Equals(newReport.SourceTier, "OfficialAgency", StringComparison.OrdinalIgnoreCase)))
        {
            var reason = newReport.IsTrending ? "Trending Hotspot Alert" : "Official Agency Advisory";
            await _alertWebhookService.NotifyIncidentAsync(createdDto, reason, cancellationToken);
        }

        return (createdDto, false);
    }

    private static int SeverityRank(string? severity) => (severity?.Trim().ToLowerInvariant()) switch
    {
        "critical" => 3,
        "high" => 2,
        "moderate" => 1,
        _ => 0
    };

    private static double CalculateHaversineDistanceMeters(double lat1, double lon1, double lat2, double lon2)
    {
        const double R = 6371000.0; // Earth radius in meters
        var dLat = (lat2 - lat1) * (Math.PI / 180.0);
        var dLon = (lon2 - lon1) * (Math.PI / 180.0);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(lat1 * (Math.PI / 180.0)) * Math.Cos(lat2 * (Math.PI / 180.0)) *
                Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        return R * c;
    }

    private static FloodReportResponseDto MapToDto(FloodReport report, double? distanceMeters)
    {
        return new FloodReportResponseDto(
            Id: report.Id,
            ReporterAlias: report.ReporterAlias,
            RawDescription: report.RawDescription,
            ExtractedLocationName: report.ExtractedLocationName,
            Barangay: report.Barangay,
            City: report.City,
            Latitude: report.Coordinates.Y,
            Longitude: report.Coordinates.X,
            EstimatedDepthInches: report.EstimatedDepthInches,
            DepthCategory: report.DepthCategory,
            PassableMotorcycle: report.PassableMotorcycle,
            PassableSedan: report.PassableSedan,
            PassableSuvJeepney: report.PassableSuvJeepney,
            AiConfidenceScore: report.AiConfidenceScore,
            ImageUrl: report.ImageUrl,
            Status: report.Status,
            CreatedAt: report.CreatedAt,
            ExpiresAt: report.ExpiresAt,
            DistanceMeters: distanceMeters,
            HazardType: report.HazardType,
            SeverityLevel: report.SeverityLevel,
            FireAlarmLevel: report.FireAlarmLevel,
            Magnitude: report.Magnitude,
            IsRoadBlocked: report.IsRoadBlocked,
            SourceTier: report.SourceTier,
            SourceName: report.SourceName,
            SourceDomain: report.SourceDomain,
            SourceUrl: report.SourceUrl,
            CorroborationCount: report.CorroborationCount,
            IsTrending: report.IsTrending,
            TrendScore: report.TrendScore
        );
    }
}
