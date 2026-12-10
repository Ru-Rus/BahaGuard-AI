using BahaGuard.Application.DTOs;
using BahaGuard.Application.Interfaces;
using BahaGuard.Application.Services;
using BahaGuard.Domain.Entities;
using BahaGuard.Infrastructure.Data;
using BahaGuard.Infrastructure.Options;
using BahaGuard.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using NetTopologySuite.Geometries;

namespace BahaGuard.UnitTests;

public class Phase10AnalyticsExportWebhookTests
{
    private static BahaGuardDbContext CreateInMemoryDb()
    {
        var options = new DbContextOptionsBuilder<BahaGuardDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new BahaGuardDbContext(options);
    }

    [Fact]
    public async Task GetIncidentAnalyticsAsync_ComputesTrendsTopCitiesAndVerifiedRatio()
    {
        await using var db = CreateInMemoryDb();
        var now = DateTimeOffset.UtcNow;

        db.FloodReports.AddRange(
            new FloodReport
            {
                RawDescription = "Flood in Marikina",
                City = "Marikina City",
                Coordinates = new Point(121.09, 14.63) { SRID = 4326 },
                HazardType = "Flood",
                SeverityLevel = "Critical",
                SourceTier = "OfficialAgency",
                Status = "Active",
                CreatedAt = now.AddHours(-2),
                ExpiresAt = now.AddHours(3)
            },
            new FloodReport
            {
                RawDescription = "Fire in Marikina",
                City = "Marikina City",
                Coordinates = new Point(121.095, 14.635) { SRID = 4326 },
                HazardType = "Fire",
                SeverityLevel = "High",
                SourceTier = "AccreditedNews",
                Status = "Active",
                CreatedAt = now.AddDays(-1),
                ExpiresAt = now.AddHours(3)
            },
            new FloodReport
            {
                RawDescription = "Citizen landslide in Baguio",
                City = "Baguio City",
                Coordinates = new Point(120.6, 16.4) { SRID = 4326 },
                HazardType = "Landslide",
                SeverityLevel = "Moderate",
                SourceTier = "CitizenReport",
                Status = "Active",
                CreatedAt = now.AddDays(-2),
                ExpiresAt = now.AddHours(3)
            },
            new FloodReport
            {
                RawDescription = "Dismissed spam",
                City = "Manila",
                Coordinates = new Point(120.98, 14.6) { SRID = 4326 },
                HazardType = "Flood",
                SourceTier = "CitizenReport",
                Status = "Dismissed",
                CreatedAt = now,
                ExpiresAt = now
            });

        await db.SaveChangesAsync();

        var service = new FloodReportService(db, new Mock<IGeminiVisionService>().Object, NullLogger<FloodReportService>.Instance);
        var analytics = await service.GetIncidentAnalyticsAsync(days: 7);

        Assert.Equal(7, analytics.WindowDays);
        Assert.Equal(3, analytics.TotalIncidents);
        Assert.Equal(3, analytics.ActiveIncidents);
        Assert.Equal(66.7, analytics.VerifiedPercentage);
        Assert.Equal(7, analytics.DailyTrend.Count);
        Assert.Equal("Marikina City", analytics.TopCities[0].City);
        Assert.Equal(2, analytics.TopCities[0].Count);
        Assert.Equal(2, analytics.TopCities[0].CriticalCount);
    }

    [Fact]
    public async Task GetExportableActiveReportsAsync_FiltersByHazardAndExcludesExpired()
    {
        await using var db = CreateInMemoryDb();
        var now = DateTimeOffset.UtcNow;

        db.FloodReports.AddRange(
            new FloodReport
            {
                RawDescription = "Active fire",
                City = "Manila",
                Coordinates = new Point(120.98, 14.6) { SRID = 4326 },
                HazardType = "Fire",
                Status = "Active",
                ExpiresAt = now.AddHours(2)
            },
            new FloodReport
            {
                RawDescription = "Active flood",
                City = "Manila",
                Coordinates = new Point(120.98, 14.61) { SRID = 4326 },
                HazardType = "Flood",
                Status = "Active",
                ExpiresAt = now.AddHours(2)
            },
            new FloodReport
            {
                RawDescription = "Expired fire",
                City = "Manila",
                Coordinates = new Point(120.98, 14.62) { SRID = 4326 },
                HazardType = "Fire",
                Status = "Active",
                ExpiresAt = now.AddMinutes(-5)
            });

        await db.SaveChangesAsync();

        var service = new FloodReportService(db, new Mock<IGeminiVisionService>().Object, NullLogger<FloodReportService>.Instance);
        var exported = await service.GetExportableActiveReportsAsync("Fire");

        Assert.Single(exported);
        Assert.Equal("Fire", exported[0].HazardType);
    }

    [Fact]
    public async Task NewsAlertIngestionService_DispatchesWebhook_WhenOfficialAgencyAlertCreated()
    {
        await using var db = CreateInMemoryDb();
        var feedReader = new Mock<INewsFeedReader>();
        var extractor = new Mock<INewsFloodExtractor>();
        var webhook = new Mock<IAlertWebhookService>();

        extractor.Setup(x => x.ExtractFloodIncidentAsync(It.IsAny<NewsAlertItem>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExtractedNewsFloodDto(
                IsFloodIncident: true,
                LocationName: "España Blvd",
                City: "Manila",
                Barangay: null,
                Latitude: 14.6091,
                Longitude: 120.9896,
                EstimatedDepthInches: 24,
                DepthCategory: "Waist",
                PassableMotorcycle: false,
                PassableSedan: false,
                PassableSuvJeepney: false,
                ConfidenceScore: 0.96m,
                Source: "MMDA",
                Summary: "MMDA: Waist-deep flood along España Blvd",
                HazardType: "Flood",
                SeverityLevel: "Critical",
                SourceTier: "OfficialAgency",
                SourceDomain: "mmda.gov.ph",
                SourceUrl: "https://mmda.gov.ph/advisory/1"));

        var service = new NewsAlertIngestionService(
            db,
            feedReader.Object,
            extractor.Object,
            Options.Create(new NewsFeedOptions { EnforceTrustedSourcesOnly = false }),
            NullLogger<NewsAlertIngestionService>.Instance,
            alertNotifier: null,
            alertWebhookService: webhook.Object);

        var result = await service.IngestDirectAlertAsync(new IngestAlertRequestDto(
            RawText: "MMDA: Waist-deep flood along España Blvd",
            Source: "MMDA"));

        Assert.NotNull(result);
        webhook.Verify(
            w => w.NotifyIncidentAsync(
                It.Is<FloodReportResponseDto>(r => r.City == "Manila" && r.SourceTier == "OfficialAgency"),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }
}
