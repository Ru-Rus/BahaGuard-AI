using BahaGuard.Application.DTOs;
using BahaGuard.Application.Interfaces;
using BahaGuard.Application.Services;
using BahaGuard.Domain.Entities;
using BahaGuard.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NetTopologySuite.Geometries;

namespace BahaGuard.UnitTests;

public class Phase8SummaryRouteAdminTests
{
    private static BahaGuardDbContext CreateInMemoryDb()
    {
        var options = new DbContextOptionsBuilder<BahaGuardDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new BahaGuardDbContext(options);
    }

    private static FloodReportService CreateService(BahaGuardDbContext db)
    {
        var visionMock = new Mock<IGeminiVisionService>();
        return new FloodReportService(db, visionMock.Object, NullLogger<FloodReportService>.Instance);
    }

    [Fact]
    public async Task GetIncidentSummaryAsync_CountsActiveByHazardAndTier_IgnoringExpired()
    {
        await using var db = CreateInMemoryDb();
        var now = DateTimeOffset.UtcNow;

        db.FloodReports.AddRange(
            new FloodReport
            {
                RawDescription = "Baha sa Espana",
                City = "Manila",
                Coordinates = new Point(120.9896, 14.6091) { SRID = 4326 },
                HazardType = "Flood",
                SeverityLevel = "Critical",
                SourceTier = "OfficialAgency",
                IsTrending = true,
                Status = "Active",
                ExpiresAt = now.AddHours(2)
            },
            new FloodReport
            {
                RawDescription = "Sunog sa Tondo",
                City = "Manila",
                Coordinates = new Point(120.9675, 14.6186) { SRID = 4326 },
                HazardType = "Fire",
                SeverityLevel = "High",
                SourceTier = "AccreditedNews",
                IsTrending = false,
                Status = "Active",
                ExpiresAt = now.AddHours(2)
            },
            new FloodReport
            {
                RawDescription = "Expired report",
                City = "Manila",
                Coordinates = new Point(121.0, 14.6) { SRID = 4326 },
                HazardType = "Landslide",
                SeverityLevel = "High",
                SourceTier = "CitizenReport",
                Status = "Active",
                ExpiresAt = now.AddMinutes(-10)
            });

        await db.SaveChangesAsync();

        var service = CreateService(db);
        var summary = await service.GetIncidentSummaryAsync();

        Assert.Equal(2, summary.TotalActive);
        Assert.Equal(1, summary.TrendingCount);
        Assert.Equal(2, summary.CriticalCount);
        Assert.Equal(1, summary.ByHazardType["Flood"]);
        Assert.Equal(1, summary.ByHazardType["Fire"]);
        Assert.Equal(0, summary.ByHazardType["Landslide"]);
        Assert.Equal(1, summary.BySourceTier["OfficialAgency"]);
        Assert.Equal(1, summary.BySourceTier["AccreditedNews"]);
    }

    [Fact]
    public async Task CheckRouteHazardsAsync_FlagsBlockingHazardOnCorridor_AndIgnoresFarHazard()
    {
        await using var db = CreateInMemoryDb();
        var now = DateTimeOffset.UtcNow;

        db.FloodReports.AddRange(
            new FloodReport
            {
                RawDescription = "Waist-deep flood along corridor",
                City = "Quezon City",
                Coordinates = new Point(121.0048, 14.6245) { SRID = 4326 },
                HazardType = "Flood",
                DepthCategory = "Waist",
                EstimatedDepthInches = 26,
                PassableMotorcycle = false,
                PassableSedan = false,
                PassableSuvJeepney = false,
                SeverityLevel = "Critical",
                Status = "Active",
                ExpiresAt = now.AddHours(2)
            },
            new FloodReport
            {
                RawDescription = "Far away fire in Cebu",
                City = "Cebu City",
                Coordinates = new Point(123.8854, 10.3157) { SRID = 4326 },
                HazardType = "Fire",
                SeverityLevel = "Critical",
                Status = "Active",
                ExpiresAt = now.AddHours(2)
            });

        await db.SaveChangesAsync();

        var service = CreateService(db);
        var result = await service.CheckRouteHazardsAsync(new RouteCheckRequestDto(
            StartLatitude: 14.6091,
            StartLongitude: 120.9896,
            EndLatitude: 14.6400,
            EndLongitude: 121.0200,
            VehicleType: "Sedan",
            BufferMeters: 500));

        Assert.False(result.IsSafe);
        Assert.Equal("Avoid", result.RiskLevel);
        Assert.Equal(1, result.TotalHazardsOnRoute);
        Assert.Equal(1, result.BlockingHazardsCount);
        Assert.Single(result.Hazards);
        Assert.True(result.Hazards[0].IsBlocking);
    }

    [Fact]
    public async Task CheckRouteHazardsAsync_ShallowFloodForSuv_ReturnsCaution()
    {
        await using var db = CreateInMemoryDb();
        var now = DateTimeOffset.UtcNow;

        db.FloodReports.Add(new FloodReport
        {
            RawDescription = "Ankle-deep gutter flood",
            City = "Manila",
            Coordinates = new Point(121.0048, 14.6245) { SRID = 4326 },
            HazardType = "Flood",
            DepthCategory = "Ankle",
            EstimatedDepthInches = 6,
            PassableMotorcycle = true,
            PassableSedan = true,
            PassableSuvJeepney = true,
            SeverityLevel = "Low",
            Status = "Active",
            ExpiresAt = now.AddHours(2)
        });

        await db.SaveChangesAsync();

        var service = CreateService(db);
        var result = await service.CheckRouteHazardsAsync(new RouteCheckRequestDto(
            StartLatitude: 14.6091,
            StartLongitude: 120.9896,
            EndLatitude: 14.6400,
            EndLongitude: 121.0200,
            VehicleType: "SUV",
            BufferMeters: 500));

        Assert.True(result.IsSafe);
        Assert.Equal("Caution", result.RiskLevel);
        Assert.Equal(1, result.TotalHazardsOnRoute);
        Assert.Equal(0, result.BlockingHazardsCount);
    }

    [Fact]
    public async Task DismissReportAsync_MarksDismissedAndRemovesFromActive()
    {
        await using var db = CreateInMemoryDb();
        var now = DateTimeOffset.UtcNow;

        var report = new FloodReport
        {
            RawDescription = "Spam report",
            City = "Manila",
            Coordinates = new Point(120.9896, 14.6091) { SRID = 4326 },
            HazardType = "Flood",
            IsTrending = true,
            TrendScore = 80m,
            Status = "Active",
            ExpiresAt = now.AddHours(3)
        };
        db.FloodReports.Add(report);
        await db.SaveChangesAsync();

        var service = CreateService(db);
        var dismissed = await service.DismissReportAsync(report.Id);

        Assert.Equal("Dismissed", dismissed.Status);

        var active = await service.GetActiveReportsAsync();
        Assert.Empty(active);
    }
}
