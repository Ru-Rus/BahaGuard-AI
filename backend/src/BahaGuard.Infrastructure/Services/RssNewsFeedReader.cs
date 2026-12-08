using System.Text.RegularExpressions;
using System.Xml.Linq;
using BahaGuard.Application.DTOs;
using BahaGuard.Application.Interfaces;
using BahaGuard.Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BahaGuard.Infrastructure.Services;

/// <summary>
/// Resilient RSS/Atom news feed parser that polls public Philippine disaster, weather, and traffic feeds.
/// Extracts alert items and falls back safely to curated emergency bulletins when offline or feeds are unreachable.
/// </summary>
public class RssNewsFeedReader : INewsFeedReader
{
    private readonly HttpClient _httpClient;
    private readonly NewsFeedOptions _options;
    private readonly ILogger<RssNewsFeedReader> _logger;

    public RssNewsFeedReader(
        HttpClient httpClient,
        IOptions<NewsFeedOptions> options,
        ILogger<RssNewsFeedReader> logger)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<IReadOnlyList<NewsAlertItem>> FetchLatestAlertsAsync(CancellationToken cancellationToken = default)
    {
        var items = new List<NewsAlertItem>();

        foreach (var url in _options.FeedUrls)
        {
            try
            {
                _logger.LogInformation("Polling news alert feed: {Url}", url);
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Add("User-Agent", "BahaGuard-AI-News-Ingestion/1.0 (+https://bahaguard.ai)");

                using var response = await _httpClient.SendAsync(request, cancellationToken);
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("Feed {Url} returned HTTP status {StatusCode}", url, response.StatusCode);
                    continue;
                }

                var content = await response.Content.ReadAsStringAsync(cancellationToken);
                var parsedItems = ParseRssXml(content, DetermineSourceName(url));

                if (_options.EnforceTrustedSourcesOnly)
                {
                    var trustedItems = parsedItems
                        .Where(i => TrustedSourceRegistry.Match(i, _options.TrustedSources) != null)
                        .ToList();

                    var dropped = parsedItems.Count - trustedItems.Count;
                    if (dropped > 0)
                    {
                        _logger.LogInformation("Filtered out {Dropped} untrusted RSS items from {Url}.", dropped, url);
                    }

                    items.AddRange(trustedItems);
                }
                else
                {
                    items.AddRange(parsedItems);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Failed to poll feed from {Url}. Gracefully proceeding.", url);
            }
        }

        // In development or when external network feeds yield no items, inject realistic official mock bulletins
        if (_options.IncludeMockFeedsInDevelopment && items.Count == 0)
        {
            _logger.LogInformation("No external RSS alerts retrieved; loading simulated official disaster bulletins.");
            items.AddRange(GetSimulatedOfficialBulletins());
        }

        return items;
    }

    /// <summary>
    /// Parses RSS 2.0 or Atom XML content into a structured list of NewsAlertItem objects.
    /// Extracts Google News &lt;source url="..."&gt; publisher domains for strict credibility checks.
    /// Public to enable rigorous unit testing.
    /// </summary>
    public static IReadOnlyList<NewsAlertItem> ParseRssXml(string xmlContent, string defaultSource)
    {
        var results = new List<NewsAlertItem>();
        if (string.IsNullOrWhiteSpace(xmlContent)) return results;

        try
        {
            var doc = XDocument.Parse(xmlContent);

            // 1. Try RSS 2.0 (<rss><channel><item>)
            var channel = doc.Root?.Element("channel");
            var channelTitle = channel?.Element("title")?.Value;
            var channelLink = channel?.Element("link")?.Value;
            var effectiveSource = !string.IsNullOrWhiteSpace(channelTitle) ? channelTitle.Trim() : defaultSource;

            var rssItems = channel?.Elements("item");
            if (rssItems != null)
            {
                foreach (var el in rssItems)
                {
                    var title = el.Element("title")?.Value ?? string.Empty;
                    var rawDesc = el.Element("description")?.Value ?? string.Empty;
                    var cleanDesc = StripHtmlTags(rawDesc);
                    var link = el.Element("link")?.Value;
                    var pubDateStr = el.Element("pubDate")?.Value;

                    var pubDate = DateTimeOffset.TryParse(pubDateStr, out var parsedDate)
                        ? parsedDate
                        : DateTimeOffset.UtcNow;

                    var sourceEl = el.Element("source");
                    var itemSource = sourceEl?.Value;
                    var publisherUrl = sourceEl?.Attribute("url")?.Value ?? channelLink;
                    var source = !string.IsNullOrWhiteSpace(itemSource) ? itemSource.Trim() : effectiveSource;

                    if (!string.IsNullOrWhiteSpace(title) || !string.IsNullOrWhiteSpace(cleanDesc))
                    {
                        results.Add(new NewsAlertItem(
                            Title: title.Trim(),
                            Description: cleanDesc.Trim(),
                            Source: source,
                            PublishedAt: pubDate,
                            Link: link?.Trim(),
                            PublisherUrl: publisherUrl?.Trim()
                        ));
                    }
                }
            }

            // 2. Try Atom feed (<feed><entry>)
            var atomEntries = doc.Root?.Elements().Where(e => e.Name.LocalName == "entry");
            if (atomEntries != null && atomEntries.Any())
            {
                foreach (var entry in atomEntries)
                {
                    var title = entry.Elements().FirstOrDefault(e => e.Name.LocalName == "title")?.Value ?? string.Empty;
                    var summary = entry.Elements().FirstOrDefault(e => e.Name.LocalName == "summary" || e.Name.LocalName == "content")?.Value ?? string.Empty;
                    var cleanDesc = StripHtmlTags(summary);
                    var link = entry.Elements().FirstOrDefault(e => e.Name.LocalName == "link")?.Attribute("href")?.Value;
                    var publishedStr = entry.Elements().FirstOrDefault(e => e.Name.LocalName == "published" || e.Name.LocalName == "updated")?.Value;

                    var pubDate = DateTimeOffset.TryParse(publishedStr, out var parsedDate)
                        ? parsedDate
                        : DateTimeOffset.UtcNow;

                    if (!string.IsNullOrWhiteSpace(title) || !string.IsNullOrWhiteSpace(cleanDesc))
                    {
                        results.Add(new NewsAlertItem(
                            Title: title.Trim(),
                            Description: cleanDesc.Trim(),
                            Source: defaultSource,
                            PublishedAt: pubDate,
                            Link: link?.Trim()
                        ));
                    }
                }
            }
        }
        catch
        {
            // Invalid XML - return whatever was parsed
        }

        return results;
    }

    private static string DetermineSourceName(string url)
    {
        if (url.Contains("google.com", StringComparison.OrdinalIgnoreCase)) return "Google News (Philippines)";
        if (url.Contains("inquirer.net", StringComparison.OrdinalIgnoreCase)) return "Inquirer Metro Alerts";
        if (url.Contains("gmanetwork.com", StringComparison.OrdinalIgnoreCase)) return "GMA Integrated News";
        if (url.Contains("pagasa", StringComparison.OrdinalIgnoreCase)) return "DOST-PAGASA Heavy Rainfall Bulletin";
        if (url.Contains("phivolcs", StringComparison.OrdinalIgnoreCase)) return "DOST-PHIVOLCS Earthquake Bulletin";
        if (url.Contains("bfp", StringComparison.OrdinalIgnoreCase)) return "Bureau of Fire Protection (BFP)";
        if (url.Contains("mmda", StringComparison.OrdinalIgnoreCase)) return "MMDA Traffic & Flood Monitoring";
        return "Disaster Feed Broadcast";
    }

    private static string StripHtmlTags(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return string.Empty;
        var decoded = System.Net.WebUtility.HtmlDecode(input);
        return Regex.Replace(decoded, "<.*?>", string.Empty).Trim();
    }

    /// <summary>
    /// Realistic simulated official MMDA, PAGASA, BFP, PHIVOLCS, and accredited news advisories
    /// representing real-world nationwide Philippine multi-hazard incidents.
    /// </summary>
    public static IReadOnlyList<NewsAlertItem> GetSimulatedOfficialBulletins()
    {
        var now = DateTimeOffset.UtcNow;
        return
        [
            new NewsAlertItem(
                Title: "MMDA Alert: Gutter-deep flood along Taft Ave. cor. Pedro Gil as of 2:30 PM",
                Description: "FLOOD ALERT: As of 2:30 PM, gutter-deep flood (4-5 inches) reported along Taft Avenue corner Pedro Gil, Manila. Passable to all types of vehicles but traffic is slow moving.",
                Source: "Official MMDA Advisory",
                PublishedAt: now.AddMinutes(-20),
                Link: "https://mmda.gov.ph/traffic-updates",
                PublisherUrl: "https://mmda.gov.ph"
            ),
            new NewsAlertItem(
                Title: "PAGASA Heavy Rainfall Warning: Knee-deep flood along España Boulevard UST Area",
                Description: "Severe thunderstorm advisory: Knee-deep water (15 inches) accumulated along España Boulevard in front of UST Main Building. Not passable to light vehicles and sedans. Heavy trucks and buses only.",
                Source: "DOST-PAGASA Bulletin",
                PublishedAt: now.AddMinutes(-35),
                Link: "https://bagong.pagasa.dost.gov.ph",
                PublisherUrl: "https://pagasa.dost.gov.ph"
            ),
            new NewsAlertItem(
                Title: "GMA News: Waist-deep flooding shuts down Araneta Avenue corner E. Rodriguez",
                Description: "FLOOD WATCH: Non-stop Habagat rain has caused waist-deep flash flooding (28 inches) along Araneta Avenue near Talayan Creek, Quezon City. Completely impassable to all vehicles including SUVs.",
                Source: "GMA Integrated News",
                PublishedAt: now.AddMinutes(-50),
                Link: "https://www.gmanetwork.com/news/flood-alert",
                PublisherUrl: "https://www.gmanetwork.com"
            ),
            new NewsAlertItem(
                Title: "Inquirer Alert: Half-tire flood along Rizal Avenue Blumentritt Santa Cruz",
                Description: "Flooding reported along Rizal Avenue corner Blumentritt Street, Santa Cruz, Manila. Water is half-tire deep (approx 10 inches). Not passable to single motorcycles, sedans proceed with caution.",
                Source: "Inquirer Metro Alerts",
                PublishedAt: now.AddMinutes(-15),
                Link: "https://newsinfo.inquirer.net/metro",
                PublisherUrl: "https://inquirer.net"
            ),
            new NewsAlertItem(
                Title: "BFP Fire Alert: 3rd Alarm residential fire hits Tondo, Manila",
                Description: "Bureau of Fire Protection raised a 3rd alarm fire in a residential block in Tondo, Manila. Nearby roads closed for fire truck access.",
                Source: "Bureau of Fire Protection (BFP)",
                PublishedAt: now.AddMinutes(-12),
                Link: "https://bfp.gov.ph/alerts/tondo-3rd-alarm",
                PublisherUrl: "https://bfp.gov.ph"
            ),
            new NewsAlertItem(
                Title: "DPWH / GMA News: Landslide blocks Kennon Road in Baguio City",
                Description: "A landslide triggered by continuous monsoon rain made Kennon Road in Baguio City impassable to all vehicles. Motorists advised to take Marcos Highway.",
                Source: "GMA Integrated News",
                PublishedAt: now.AddMinutes(-25),
                Link: "https://www.gmanetwork.com/news/regions/kennon-road-landslide",
                PublisherUrl: "https://www.gmanetwork.com"
            ),
            new NewsAlertItem(
                Title: "PHIVOLCS Bulletin: Magnitude 5.4 earthquake hits Davao City",
                Description: "DOST-PHIVOLCS recorded a magnitude 5.4 tectonic earthquake near Davao City. Aftershocks are expected.",
                Source: "DOST-PHIVOLCS",
                PublishedAt: now.AddMinutes(-18),
                Link: "https://phivolcs.dost.gov.ph/earthquake/davao-m54",
                PublisherUrl: "https://phivolcs.dost.gov.ph"
            ),
            new NewsAlertItem(
                Title: "Palace declares suspension of government work and classes in Metro Manila",
                Description: "Executive Secretary announces suspension of classes at all levels in public and private schools due to continuous heavy rainfall.",
                Source: "Official Gazette",
                PublishedAt: now.AddMinutes(-60),
                Link: "https://officialgazette.gov.ph",
                PublisherUrl: "https://officialgazette.gov.ph"
            )
        ];
    }
}
