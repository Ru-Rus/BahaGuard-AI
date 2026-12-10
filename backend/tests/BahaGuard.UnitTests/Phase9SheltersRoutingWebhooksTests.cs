using System.Net;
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

public class Phase9SheltersRoutingWebhooksTests
{
    private static BahaGuardDbContext CreateInMemoryDb()
    {
        var options = new DbContextOptionsBuilder<BahaGuardDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new BahaGuardDbContext(options);
    }

    [Fact]
    public async Task EvacuationCenterService_NearestSafe_SkipsHazardImpactedShelter()
    {
        await using var db = CreateInMemoryDb();
        var now = DateTimeOffset.UtcNow;

        // Place an active critical flood right next to Marikina Sports Center (14.6345, 121.0977)
        db.FloodReports.Add(new FloodReport
        {
            RawDescription = "Severe flood at Marikina Sports Center",
            City = "Marikina City",
            Coordinates = new Point(121.0978, 14.6346) { SRID = 4326 },
            HazardType = "Flood",
            SeverityLevel = "Critical",
            Status = "Active",
            ExpiresAt = now.AddHours(3)
        });
        await db.SaveChangesAsync();

        var service = new EvacuationCenterService(db);

        // User is right next to Marikina Sports Center
        var nearestSafe = await service.GetNearestSafeCenterAsync(14.6345, 121.0977);

        Assert.NotNull(nearestSafe);
        Assert.True(nearestSafe!.IsHazardFree);
        Assert.NotEqual("ncr-marikina-sports", nearestSafe.Id);

        var nearbyAll = await service.GetNearbyCentersAsync(14.6345, 121.0977, radiusMeters: 15000);
        var marikina = nearbyAll.First(c => c.Id == "ncr-marikina-sports");
        Assert.False(marikina.IsHazardFree);
        Assert.Equal(1, marikina.NearbyHazardCount);
    }

    [Fact]
    public async Task CheckRouteHazardsAsync_MultiSegmentWaypoints_DetectsHazardOnCurvedRoad()
    {
        await using var db = CreateInMemoryDb();
        var now = DateTimeOffset.UtcNow;

        // Hazard located at bend waypoint (14.6200, 121.0500), far from straight line between (14.60, 121.00) and (14.64, 121.00)
        db.FloodReports.Add(new FloodReport
        {
            RawDescription = "Active fire along curved bypass road",
            City = "Quezon City",
            Coordinates = new Point(121.0500, 14.6200) { SRID = 4326 },
            HazardType = "Fire",
            FireAlarmLevel = "2nd Alarm",
            SeverityLevel = "High",
            Status = "Active",
            ExpiresAt = now.AddHours(3)
        });
        await db.SaveChangesAsync();

        var visionMock = new Mock<IGeminiVisionService>();
        var service = new FloodReportService(db, visionMock.Object, NullLogger<FloodReportService>.Instance);

        var curvedRoute = await service.CheckRouteHazardsAsync(new RouteCheckRequestDto(
            StartLatitude: 14.6000,
            StartLongitude: 121.0000,
            EndLatitude: 14.6400,
            EndLongitude: 121.0000,
            VehicleType: "Sedan",
            BufferMeters: 500,
            Waypoints:
            [
                new RouteCoordinateDto(14.6000, 121.0000),
                new RouteCoordinateDto(14.6200, 121.0500),
                new RouteCoordinateDto(14.6400, 121.0000)
            ]));

        Assert.False(curvedRoute.IsSafe);
        Assert.Equal("Avoid", curvedRoute.RiskLevel);
        Assert.Equal(1, curvedRoute.BlockingHazardsCount);
    }

    [Fact]
    public async Task AlertWebhookService_DispatchesDiscordAndRespectsCooldown()
    {
        var callCount = 0;
        var handler = new FakeHttpMessageHandler(_ =>
        {
            callCount++;
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        });
        var httpClient = new HttpClient(handler);

        var opts = Options.Create(new AlertWebhookOptions
        {
            Enabled = true,
            DiscordWebhookUrl = "https://discord.com/api/webhooks/test/token",
            CooldownMinutes = 15,
            PublicAppUrl = "https://bahaguard.app"
        });

        var service = new AlertWebhookService(httpClient, opts, NullLogger<AlertWebhookService>.Instance);

        var report = new FloodReportResponseDto(
            Id: Guid.NewGuid(),
            ReporterAlias: "BFP NCR",
            RawDescription: "3rd alarm fire in Tondo",
            ExtractedLocationName: "Tondo",
            Barangay: null,
            City: "Manila",
            Latitude: 14.6186,
            Longitude: 120.9675,
            EstimatedDepthInches: 0,
            DepthCategory: "Dry",
            PassableMotorcycle: false,
            PassableSedan: false,
            PassableSuvJeepney: false,
            AiConfidenceScore: 0.95m,
            ImageUrl: null,
            Status: "Active",
            CreatedAt: DateTimeOffset.UtcNow,
            ExpiresAt: DateTimeOffset.UtcNow.AddHours(4),
            DistanceMeters: null,
            HazardType: "Fire",
            SeverityLevel: "Critical",
            FireAlarmLevel: "3rd Alarm",
            SourceTier: "OfficialAgency",
            SourceName: "BFP",
            IsTrending: true);

        await service.NotifyIncidentAsync(report, "Trending Hotspot Alert");
        await service.NotifyIncidentAsync(report, "Trending Hotspot Alert"); // Should be suppressed by cooldown

        Assert.Equal(1, callCount);
    }

    private sealed class FakeHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }
}
