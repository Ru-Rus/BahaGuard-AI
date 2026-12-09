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

public class TrendingHotspotTests
{
    [Fact]
    public void TrendingScoreCalculator_SingleLowCitizenReport_ShouldNotTrend()
    {
        var report = FloodReport.Create("Gutter flood", "Taft Ave", 14.5776, 120.9886, 4, "Gutter", true, true, true, 0.88m,
            hazardType: "Flood", severityLevel: "Low", sourceTier: "CitizenReport");

        var (score, isTrending) = TrendingScoreCalculator.Evaluate(report, report.CreatedAt.AddMinutes(5));

        Assert.False(isTrending);
        Assert.True(score < TrendingScoreCalculator.TrendingScoreThreshold);
    }

    [Fact]
    public void TrendingScoreCalculator_OfficialCriticalFireAndCorroboratedCitizenReport_ShouldTrend()
    {
        var fire = FloodReport.Create("3rd alarm sunog in Tondo", "Tondo", 14.6167, 120.9667, 0, "Dry", false, false, false, 0.96m,
            hazardType: "Fire", severityLevel: "Critical", fireAlarmLevel: "3rd Alarm", isRoadBlocked: true, sourceTier: "OfficialAgency");

        var (fireScore, fireTrending) = TrendingScoreCalculator.Evaluate(fire, fire.CreatedAt.AddMinutes(10));
        Assert.True(fireTrending);
        Assert.True(fireScore >= 60m);

        var citizenFlood = FloodReport.Create("Knee-deep baha", "España Blvd", 14.6091, 120.9903, 15, "Knee", false, false, true, 0.88m,
            hazardType: "Flood", severityLevel: "High", sourceTier: "CitizenReport");
        citizenFlood.CorroborationCount = 3;

        var (_, citizenTrending) = TrendingScoreCalculator.Evaluate(citizenFlood, citizenFlood.CreatedAt.AddMinutes(10));
        Assert.True(citizenTrending);
    }

    [Fact]
    public void TrendingScoreCalculator_StaleOrRecedingIncident_ShouldCoolDown()
    {
        var report = FloodReport.Create("Waist-deep baha", "Araneta Ave", 14.6200, 121.0135, 28, "Waist", false, false, false, 0.95m,
            hazardType: "Flood", severityLevel: "Critical", isRoadBlocked: true, sourceTier: "OfficialAgency");
        report.CorroborationCount = 2;

        // 7 hours later without fresh corroboration -> cooled down
        var (staleScore, staleTrending) = TrendingScoreCalculator.Evaluate(report, report.CreatedAt.AddHours(7));
        Assert.False(staleTrending);
        Assert.True(staleScore < 60m);

        // Receding status -> score 0, not trending
        report.Status = "Receding";
        var (recedingScore, recedingTrending) = TrendingScoreCalculator.Evaluate(report, report.CreatedAt.AddMinutes(5));
        Assert.Equal(0m, recedingScore);
        Assert.False(recedingTrending);
    }

    [Fact]
    public async Task NewsIngestion_CorroboratingCredibleReports_ShouldPromoteToTrendingAndBroadcastSignalR()
    {
        var dbOptions = new DbContextOptionsBuilder<BahaGuardDbContext>()
            .UseInMemoryDatabase($"TrendingIngest_{Guid.NewGuid()}")
            .Options;
        await using var db = new BahaGuardDbContext(dbOptions);

        var items = new List<NewsAlertItem>
        {
            new("GMA News: Landslide hits Kennon Road Baguio", "Landslide blocks Kennon Road.", "GMA Integrated News", DateTimeOffset.UtcNow,
                Link: "https://www.gmanetwork.com/news/kennon-1", PublisherUrl: "https://www.gmanetwork.com"),
            new("Inquirer: Kennon Road impassable due to landslide", "Major landslide on Kennon Road in Baguio.", "Inquirer", DateTimeOffset.UtcNow,
                Link: "https://newsinfo.inquirer.net/kennon-2", PublisherUrl: "https://inquirer.net")
        };

        var feedReader = new Mock<INewsFeedReader>();
        feedReader.Setup(r => r.FetchLatestAlertsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(items);

        var extractor = new Mock<INewsFloodExtractor>();
        extractor.Setup(e => e.ExtractFloodIncidentAsync(It.IsAny<NewsAlertItem>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((NewsAlertItem item, CancellationToken _) =>
                NewsFloodExtractor.ExtractUsingLocalRules(item, $"{item.Title} {item.Description}"));

        var notifier = new Mock<IFloodAlertNotifier>();

        var service = new NewsAlertIngestionService(
            db,
            feedReader.Object,
            extractor.Object,
            Options.Create(new NewsFeedOptions { DeduplicationRadiusMeters = 250, EnforceTrustedSourcesOnly = true }),
            NullLogger<NewsAlertIngestionService>.Instance,
            notifier.Object);

        var result = await service.IngestLatestFeedsAsync();

        Assert.Equal(1, result.NewReportsCreated);
        Assert.Equal(1, result.DuplicatesMerged);

        var saved = await db.FloodReports.SingleAsync();
        Assert.True(saved.IsTrending);
        Assert.Equal(2, saved.CorroborationCount);
        Assert.True(saved.TrendScore >= 60m);

        notifier.Verify(n => n.BroadcastTrendingAlertAsync(
            It.Is<FloodReportResponseDto>(dto => dto.Id == saved.Id && dto.IsTrending),
            It.IsAny<CancellationToken>()), Times.AtLeastOnce);
    }

    [Fact]
    public async Task FloodReportService_ConfirmAndGetTrendingHotspots_ShouldRankFilterAndCoolDown()
    {
        var dbOptions = new DbContextOptionsBuilder<BahaGuardDbContext>()
            .UseInMemoryDatabase($"TrendingService_{Guid.NewGuid()}")
            .Options;
        await using var db = new BahaGuardDbContext(dbOptions);

        var flood = FloodReport.Create("Knee-deep baha", "España Blvd", 14.6091, 120.9903, 15, "Knee", false, false, true, 0.88m,
            city: "Manila", hazardType: "Flood", severityLevel: "High", sourceTier: "CitizenReport");
        var fire = FloodReport.Create("Task Force Alpha sunog", "Tondo", 14.6167, 120.9667, 0, "Dry", false, false, false, 0.96m,
            city: "Manila", hazardType: "Fire", severityLevel: "Critical", fireAlarmLevel: "Task Force Alpha", isRoadBlocked: true, sourceTier: "OfficialAgency");
        TrendingScoreCalculator.Apply(fire);

        db.FloodReports.AddRange(flood, fire);
        await db.SaveChangesAsync();

        var service = new FloodReportService(db, new Mock<IGeminiVisionService>().Object, NullLogger<FloodReportService>.Instance);

        // Confirm citizen flood twice -> CorroborationCount reaches 3 -> promoted to trending!
        await service.ConfirmReportAsync(flood.Id, new ConfirmReportRequestDto(StillFlooded: true));
        await service.ConfirmReportAsync(flood.Id, new ConfirmReportRequestDto(StillFlooded: true));

        var allTrending = await service.GetTrendingHotspotsAsync(limit: 10);
        Assert.Equal(2, allTrending.Count);
        Assert.Equal(fire.Id, allTrending[0].Id); // Higher TrendScore ranked first

        var firesOnly = await service.GetTrendingHotspotsAsync(limit: 10, hazardType: "Fire");
        Assert.Single(firesOnly);
        Assert.Equal("Fire", firesOnly[0].HazardType);

        // Subsidence confirmed -> cools down and leaves trending list
        await service.ConfirmReportAsync(flood.Id, new ConfirmReportRequestDto(StillFlooded: false));
        var afterSubsidence = await service.GetTrendingHotspotsAsync(limit: 10);
        Assert.Single(afterSubsidence);
        Assert.Equal(fire.Id, afterSubsidence[0].Id);
    }
}
