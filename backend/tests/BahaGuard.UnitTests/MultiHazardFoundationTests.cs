using BahaGuard.Application.DTOs;
using BahaGuard.Application.Interfaces;
using BahaGuard.Application.Services;
using BahaGuard.Domain.Entities;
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

public class MultiHazardFoundationTests
{
    [Fact]
    public void TaglishNormalizer_WithFireReport_ShouldClassifyFireAndAlarmLevel()
    {
        var result = TaglishNormalizer.Normalize("Malaking sunog sa Tondo Manila, 3rd alarm na ayon sa BFP!");

        Assert.True(result.IsValidFloodReport);
        Assert.Equal("Fire", result.HazardType);
        Assert.Equal("High", result.SeverityLevel);
        Assert.Equal("3rd Alarm", result.FireAlarmLevel);
        Assert.True(result.IsRoadBlocked);
        Assert.Contains("Tondo", result.NormalizedLocation);
    }

    [Fact]
    public void TaglishNormalizer_WithLandslideReport_ShouldClassifyLandslideAndRoadBlocked()
    {
        var result = TaglishNormalizer.Normalize("May pagguho ng lupa at landslide sa Kennon Road Baguio, hindi madaanan!");

        Assert.True(result.IsValidFloodReport);
        Assert.Equal("Landslide", result.HazardType);
        Assert.Equal("Critical", result.SeverityLevel);
        Assert.True(result.IsRoadBlocked);
        Assert.Contains("Kennon Road", result.NormalizedLocation);
    }

    [Fact]
    public void TaglishNormalizer_WithEarthquakeReport_ShouldExtractMagnitude()
    {
        var result = TaglishNormalizer.Normalize("PHIVOLCS: Magnitude 5.8 earthquake felt in Davao City");

        Assert.True(result.IsValidFloodReport);
        Assert.Equal("Earthquake", result.HazardType);
        Assert.Equal("High", result.SeverityLevel);
        Assert.Equal(5.8, result.Magnitude);
        Assert.Contains("Davao", result.NormalizedLocation);
    }

    [Fact]
    public void TaglishNormalizer_WithRoadblockReport_ShouldClassifyRoadblock()
    {
        var result = TaglishNormalizer.Normalize("Natumbang puno sa Sumulong Highway Antipolo, sarado ang kalsada");

        Assert.True(result.IsValidFloodReport);
        Assert.Equal("Roadblock", result.HazardType);
        Assert.True(result.IsRoadBlocked);
        Assert.Contains("Antipolo", result.NormalizedLocation);
    }

    [Fact]
    public void TaglishNormalizer_WithFireDrill_ShouldRejectAsNonIncident()
    {
        var result = TaglishNormalizer.Normalize("Scheduled fire drill at Makati CBD office tower today");

        Assert.False(result.IsValidFloodReport);
    }

    [Fact]
    public void NewsExtractor_WithFireLandslideEarthquake_ShouldClassifyNationwideAndSourceTier()
    {
        var fireItem = new NewsAlertItem(
            Title: "BFP Alert: Task Force Alpha fire hits residential area in Tondo, Manila",
            Description: "Fire reached Task Force Alpha in Tondo. Roads around Divisoria closed.",
            Source: "BFP Official Advisory",
            PublishedAt: DateTimeOffset.UtcNow,
            Link: "https://bfp.gov.ph/alerts/tondo-fire"
        );
        var fire = NewsFloodExtractor.ExtractUsingLocalRules(fireItem, $"{fireItem.Title} {fireItem.Description}");
        Assert.NotNull(fire);
        Assert.Equal("Fire", fire.HazardType);
        Assert.Equal("Critical", fire.SeverityLevel);
        Assert.Equal("Task Force Alpha", fire.FireAlarmLevel);
        Assert.Equal("OfficialAgency", fire.SourceTier);
        Assert.Equal("bfp.gov.ph", fire.SourceDomain);

        var landslideItem = new NewsAlertItem(
            Title: "GMA News: Landslide blocks Kennon Road in Baguio City",
            Description: "A major landslide made Kennon Road impassable to all motorists.",
            Source: "GMA Integrated News",
            PublishedAt: DateTimeOffset.UtcNow,
            Link: "https://www.gmanetwork.com/news/topstories/regions/kennon-landslide"
        );
        var slide = NewsFloodExtractor.ExtractUsingLocalRules(landslideItem, $"{landslideItem.Title} {landslideItem.Description}");
        Assert.NotNull(slide);
        Assert.Equal("Landslide", slide.HazardType);
        Assert.Equal("Critical", slide.SeverityLevel);
        Assert.Equal("Baguio", slide.City);
        Assert.True(slide.IsRoadBlocked);
        Assert.Equal("AccreditedNews", slide.SourceTier);
        Assert.Equal("gmanetwork.com", slide.SourceDomain);

        var eqItem = new NewsAlertItem(
            Title: "PHIVOLCS: Magnitude 6.2 earthquake jolts Davao City",
            Description: "Strong earthquake recorded near Davao City with aftershocks expected.",
            Source: "DOST-PHIVOLCS",
            PublishedAt: DateTimeOffset.UtcNow,
            Link: "https://phivolcs.dost.gov.ph/earthquake/davao-62"
        );
        var eq = NewsFloodExtractor.ExtractUsingLocalRules(eqItem, $"{eqItem.Title} {eqItem.Description}");
        Assert.NotNull(eq);
        Assert.Equal("Earthquake", eq.HazardType);
        Assert.Equal("Critical", eq.SeverityLevel);
        Assert.Equal(6.2, eq.Magnitude);
        Assert.Equal("Davao City", eq.City);
        Assert.Equal("OfficialAgency", eq.SourceTier);
    }

    [Fact]
    public void FloodReport_GetDefaultLifetime_ShouldMatchHazardType()
    {
        Assert.Equal(TimeSpan.FromHours(3), FloodReport.GetDefaultLifetime("Flood"));
        Assert.Equal(TimeSpan.FromHours(4), FloodReport.GetDefaultLifetime("Fire"));
        Assert.Equal(TimeSpan.FromHours(12), FloodReport.GetDefaultLifetime("Earthquake"));
        Assert.Equal(TimeSpan.FromHours(24), FloodReport.GetDefaultLifetime("Landslide"));
        Assert.Equal(TimeSpan.FromHours(24), FloodReport.GetDefaultLifetime("Roadblock"));
    }

    [Fact]
    public async Task NewsIngestion_ShouldNotMergeDifferentHazardTypesAtSameLocation_AndShouldIncrementCorroborationForSameHazard()
    {
        var dbOptions = new DbContextOptionsBuilder<BahaGuardDbContext>()
            .UseInMemoryDatabase($"MultiHazardDedup_{Guid.NewGuid()}")
            .Options;
        await using var db = new BahaGuardDbContext(dbOptions);

        var items = new List<NewsAlertItem>
        {
            new("MMDA: Knee-deep flood along Taft Ave cor. Pedro Gil", "Knee-deep baha along Taft Ave.", "Official MMDA Advisory", DateTimeOffset.UtcNow, "https://mmda.gov.ph/1"),
            new("BFP: 2nd alarm fire reported along Taft Ave cor. Pedro Gil", "Sunog 2nd alarm along Taft Ave.", "BFP Official", DateTimeOffset.UtcNow, "https://bfp.gov.ph/2"),
            new("GMA News: 3rd alarm fire worsens along Taft Ave cor. Pedro Gil", "Sunog escalates to 3rd alarm along Taft Ave.", "GMA Integrated News", DateTimeOffset.UtcNow, "https://gmanetwork.com/3")
        };

        var feedReader = new Mock<INewsFeedReader>();
        feedReader.Setup(r => r.FetchLatestAlertsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(items);

        var extractor = new Mock<INewsFloodExtractor>();
        extractor.Setup(e => e.ExtractFloodIncidentAsync(It.IsAny<NewsAlertItem>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((NewsAlertItem item, CancellationToken _) =>
                NewsFloodExtractor.ExtractUsingLocalRules(item, $"{item.Title} {item.Description}"));

        var service = new NewsAlertIngestionService(
            db,
            feedReader.Object,
            extractor.Object,
            Options.Create(new NewsFeedOptions { DeduplicationRadiusMeters = 250 }),
            NullLogger<NewsAlertIngestionService>.Instance);

        var result = await service.IngestLatestFeedsAsync();

        // 1 Flood created + 1 Fire created + 1 Fire merged into the Fire (NOT into the Flood)
        Assert.Equal(2, result.NewReportsCreated);
        Assert.Equal(1, result.DuplicatesMerged);

        var saved = await db.FloodReports.ToListAsync();
        Assert.Equal(2, saved.Count);
        Assert.Single(saved, r => r.HazardType == "Flood" && r.CorroborationCount == 1);
        Assert.Single(saved, r => r.HazardType == "Fire" && r.CorroborationCount == 2 && r.FireAlarmLevel == "3rd Alarm");
    }

    [Fact]
    public async Task FloodReportService_ShouldFilterByHazardTypeAndSourceTier_AndIncrementCorroborationOnConfirm()
    {
        var dbOptions = new DbContextOptionsBuilder<BahaGuardDbContext>()
            .UseInMemoryDatabase($"MultiHazardFilter_{Guid.NewGuid()}")
            .Options;
        await using var db = new BahaGuardDbContext(dbOptions);

        var flood = FloodReport.Create("Knee-deep baha", "España Blvd", 14.6091, 120.9903, 15, "Knee", false, false, true, 0.90m,
            hazardType: "Flood", severityLevel: "High", sourceTier: "CitizenReport");
        var fire = FloodReport.Create("3rd alarm sunog", "Tondo", 14.6092, 120.9904, 0, "Dry", false, false, false, 0.96m,
            hazardType: "Fire", severityLevel: "High", fireAlarmLevel: "3rd Alarm", isRoadBlocked: true, sourceTier: "OfficialAgency");

        db.FloodReports.AddRange(flood, fire);
        await db.SaveChangesAsync();

        var service = new FloodReportService(
            db,
            new Mock<IGeminiVisionService>().Object,
            NullLogger<FloodReportService>.Instance);

        var firesOnly = await service.GetNearbyReportsAsync(new NearbyReportsQuery(14.6091, 120.9903, 5000, HazardType: "Fire"));
        Assert.Single(firesOnly);
        Assert.Equal("Fire", firesOnly[0].HazardType);
        Assert.Equal("3rd Alarm", firesOnly[0].FireAlarmLevel);

        var officialOnly = await service.GetNearbyReportsAsync(new NearbyReportsQuery(14.6091, 120.9903, 5000, SourceTier: "OfficialAgency"));
        Assert.Single(officialOnly);
        Assert.Equal("OfficialAgency", officialOnly[0].SourceTier);

        await service.ConfirmReportAsync(flood.Id, new ConfirmReportRequestDto(StillFlooded: true));
        var updated = await service.GetByIdAsync(flood.Id);
        Assert.NotNull(updated);
        Assert.Equal(2, updated.CorroborationCount);
    }
}
