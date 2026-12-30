using BahaGuard.Application.DTOs;
using BahaGuard.Application.Interfaces;
using BahaGuard.Infrastructure.AI;
using BahaGuard.Infrastructure.Data;
using BahaGuard.Infrastructure.Options;
using BahaGuard.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace BahaGuard.UnitTests;

public class CredibleSourceIngestionTests
{
    [Fact]
    public void TrustedSourceRegistry_ShouldAcceptOfficialAgenciesAndGovPhDomains()
    {
        var sources = TrustedSourceRegistry.CreateDefaultSources();

        var pagasa = new NewsAlertItem("Heavy Rainfall Warning", "Flooding expected", "DOST-PAGASA", DateTimeOffset.UtcNow,
            Link: "https://bagong.pagasa.dost.gov.ph/weather");
        var matchedPagasa = TrustedSourceRegistry.Match(pagasa, sources);
        Assert.NotNull(matchedPagasa);
        Assert.Equal("OfficialAgency", matchedPagasa.Tier);

        var lgu = new NewsAlertItem("QC DRRMO Flood Alert", "Flooding in Tatalon", "QC DRRMO", DateTimeOffset.UtcNow,
            Link: "https://quezoncity.gov.ph/advisories/flood");
        var matchedLgu = TrustedSourceRegistry.Match(lgu, sources);
        Assert.NotNull(matchedLgu);
        Assert.Equal("OfficialAgency", matchedLgu.Tier);
        Assert.Equal("quezoncity.gov.ph", matchedLgu.Domain);
    }

    [Fact]
    public void TrustedSourceRegistry_ShouldVerifyGoogleNewsItemUsingPublisherUrl()
    {
        var sources = TrustedSourceRegistry.CreateDefaultSources();

        var googleGma = new NewsAlertItem(
            Title: "Landslide blocks Kennon Road in Baguio",
            Description: "Motorists advised to avoid Kennon Road",
            Source: "GMA Network",
            PublishedAt: DateTimeOffset.UtcNow,
            Link: "https://news.google.com/rss/articles/CBMiWWh0dHBzOi8vd3d3LmdtYW5ldHdvcmsuY29t",
            PublisherUrl: "https://www.gmanetwork.com"
        );
        var matched = TrustedSourceRegistry.Match(googleGma, sources);
        Assert.NotNull(matched);
        Assert.Equal("AccreditedNews", matched.Tier);
        Assert.Equal("gmanetwork.com", matched.Domain);

        var googleFakeBlog = new NewsAlertItem(
            Title: "BREAKING: Massive sunog and baha everywhere!",
            Description: "Click here to watch viral video",
            Source: "Viral PH Clickbait",
            PublishedAt: DateTimeOffset.UtcNow,
            Link: "https://news.google.com/rss/articles/CBMiFAKE123",
            PublisherUrl: "https://viral-clickbait-ph.blogspot.com"
        );
        var rejected = TrustedSourceRegistry.Match(googleFakeBlog, sources);
        Assert.Null(rejected);
    }

    [Fact]
    public void ParseRssXml_ShouldExtractGoogleNewsPublisherUrlFromSourceAttribute()
    {
        var googleNewsXml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <rss version="2.0">
              <channel>
                <title>Google News - Philippines</title>
                <item>
                  <title>3rd alarm fire hits Tondo Manila - Inquirer</title>
                  <description>Firefighters battle 3rd alarm fire in Tondo.</description>
                  <link>https://news.google.com/rss/articles/CBMi12345</link>
                  <source url="https://newsinfo.inquirer.net">Inquirer.net</source>
                  <pubDate>Mon, 07 Dec 2026 10:00:00 +0800</pubDate>
                </item>
              </channel>
            </rss>
            """;

        var items = RssNewsFeedReader.ParseRssXml(googleNewsXml, "Google News");

        Assert.Single(items);
        Assert.Equal("Inquirer.net", items[0].Source);
        Assert.Equal("https://newsinfo.inquirer.net", items[0].PublisherUrl);
    }

    [Fact]
    public async Task IngestLatestFeeds_ShouldBlockUntrustedBlogsAndSkipCachedArticlesOnRepoll()
    {
        var dbOptions = new DbContextOptionsBuilder<BahaGuardDbContext>()
            .UseInMemoryDatabase($"CredibleIngestion_{Guid.NewGuid()}")
            .Options;
        await using var db = new BahaGuardDbContext(dbOptions);

        var batch = new List<NewsAlertItem>
        {
            new(
                Title: "BFP Alert: 3rd alarm fire hits Tondo, Manila",
                Description: "Residential fire raised to 3rd alarm in Tondo.",
                Source: "BFP",
                PublishedAt: DateTimeOffset.UtcNow,
                Link: "https://bfp.gov.ph/alerts/tondo-fire-1",
                PublisherUrl: "https://bfp.gov.ph"
            ),
            new(
                Title: "FAKE BLOG: Massive baha in España Blvd!",
                Description: "Waist-deep flood along España Blvd click now!",
                Source: "Random Blog PH",
                PublishedAt: DateTimeOffset.UtcNow,
                Link: "https://random-untrusted-blog.xyz/post-1",
                PublisherUrl: "https://random-untrusted-blog.xyz"
            )
        };

        var feedReader = new Mock<INewsFeedReader>();
        feedReader.Setup(r => r.FetchLatestAlertsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(batch);

        int extractorCalls = 0;
        var extractor = new Mock<INewsFloodExtractor>();
        extractor.Setup(e => e.ExtractFloodIncidentAsync(It.IsAny<NewsAlertItem>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((NewsAlertItem item, CancellationToken _) =>
            {
                extractorCalls++;
                return NewsFloodExtractor.ExtractUsingLocalRules(item, $"{item.Title} {item.Description}");
            });

        var service = new NewsAlertIngestionService(
            db,
            feedReader.Object,
            extractor.Object,
            Options.Create(new NewsFeedOptions { EnforceTrustedSourcesOnly = true }),
            NullLogger<NewsAlertIngestionService>.Instance);

        // 1st Poll: BFP accepted, untrusted blog dropped before extractor
        var first = await service.IngestLatestFeedsAsync();
        Assert.Equal(1, first.NewReportsCreated);
        Assert.Equal(1, first.ItemsSkippedUntrusted);
        Assert.Equal(0, first.ItemsSkippedAlreadyIngested);
        Assert.Equal(1, extractorCalls);
        Assert.Equal(1, await db.IngestedArticles.CountAsync());

        // 2nd Poll with identical items: BFP skipped via IngestedArticles cache, blog still blocked
        var second = await service.IngestLatestFeedsAsync();
        Assert.Equal(0, second.NewReportsCreated);
        Assert.Equal(1, second.ItemsSkippedAlreadyIngested);
        Assert.Equal(1, second.ItemsSkippedUntrusted);
        Assert.Equal(1, extractorCalls); // Extractor was NOT called a second time!

        // Trusted sources list should expose official agencies + accredited news
        var trustedSources = service.GetTrustedSources();
        Assert.Contains(trustedSources, s => s.Domain == "pagasa.dost.gov.ph" && s.Tier == "OfficialAgency");
        Assert.Contains(trustedSources, s => s.Domain == "gmanetwork.com" && s.Tier == "AccreditedNews");
    }
}
