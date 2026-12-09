using BahaGuard.Application.DTOs;
using BahaGuard.Domain.Entities;
using BahaGuard.Infrastructure.AI;
using BahaGuard.Infrastructure.Data;
using BahaGuard.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace BahaGuard.UnitTests;

public class NationwideGeocodingAndAuditTests
{
    [Fact]
    public void PhGeocodingService_SearchLocalGazetteer_ShouldResolveLuzonVisayasAndMindanao()
    {
        var baguio = PhGeocodingService.SearchLocalGazetteer("Kennon Road Baguio", 3);
        Assert.NotEmpty(baguio);
        Assert.Equal("Baguio", baguio[0].City);
        Assert.Equal("Benguet", baguio[0].Province);
        Assert.InRange(baguio[0].Latitude, 16.0, 17.0);

        var cebu = PhGeocodingService.SearchLocalGazetteer("Cebu City", 3);
        Assert.NotEmpty(cebu);
        Assert.Equal("Cebu City", cebu[0].City);
        Assert.InRange(cebu[0].Latitude, 10.0, 11.0);

        var davao = PhGeocodingService.SearchLocalGazetteer("Davao", 3);
        Assert.NotEmpty(davao);
        Assert.Equal("Davao City", davao[0].City);
        Assert.InRange(davao[0].Latitude, 6.5, 7.5);
    }

    [Fact]
    public void PhGeocodingService_ParseNominatimJson_ShouldExtractCityProvinceAndCoordinates()
    {
        var json = """
            [
              {
                "display_name": "Session Road, Baguio, Benguet, Philippines",
                "lat": "16.4120",
                "lon": "120.5973",
                "address": {
                  "city": "Baguio",
                  "state": "Cordillera Administrative Region"
                }
              }
            ]
            """;

        var results = PhGeocodingService.ParseNominatimJson(json);

        Assert.Single(results);
        Assert.Equal("Baguio", results[0].City);
        Assert.Equal("Cordillera Administrative Region", results[0].Province);
        Assert.Equal(16.4120, results[0].Latitude, 4);
        Assert.Equal(120.5973, results[0].Longitude, 4);
        Assert.Equal("Nominatim", results[0].Source);
    }

    [Fact]
    public async Task PropertyAuditService_ShouldResolveNationwideLocationAndComputeMultiHazardBreakdown()
    {
        var dbOptions = new DbContextOptionsBuilder<BahaGuardDbContext>()
            .UseInMemoryDatabase($"NationwideAudit_{Guid.NewGuid()}")
            .Options;
        await using var db = new BahaGuardDbContext(dbOptions);

        // Seed multi-hazard incidents near Kennon Road, Baguio (16.3735, 120.6050)
        var landslide = FloodReport.Create("Major landslide blocking Kennon Road", "Kennon Road", 16.3735, 120.6050, 0, "Dry",
            false, false, false, 0.95m, city: "Baguio", hazardType: "Landslide", severityLevel: "Critical", isRoadBlocked: true);
        var fire = FloodReport.Create("2nd alarm fire near Camp 7", "Kennon Road", 16.3736, 120.6051, 0, "Dry",
            false, false, false, 0.90m, city: "Baguio", hazardType: "Fire", severityLevel: "High", fireAlarmLevel: "2nd Alarm");

        db.FloodReports.AddRange(landslide, fire);
        await db.SaveChangesAsync();

        var geocoder = new PhGeocodingService(new HttpClient(), NullLogger<PhGeocodingService>.Instance);
        var service = new PropertyAuditService(
            db,
            new HttpClient(),
            Options.Create(new GeminiOptions { ApiKey = "" }),
            NullLogger<PropertyAuditService>.Instance,
            geocoder);

        var audit = await service.AuditPropertyAsync(new PropertyAuditQuery(
            Address: "Kennon Road, Baguio",
            Latitude: null,
            Longitude: null,
            RadiusMeters: 1000
        ));

        Assert.Contains("Kennon Road", audit.ResolvedLocationName);
        Assert.InRange(audit.Latitude, 16.0, 17.0);
        Assert.Equal(2, audit.HistoricalIncidentsCount);
        Assert.NotNull(audit.HazardBreakdown);
        Assert.Equal(1, audit.HazardBreakdown.Landslide.IncidentsCount);
        Assert.True(audit.HazardBreakdown.Landslide.RiskScore >= 7);
        Assert.Equal(1, audit.HazardBreakdown.Fire.IncidentsCount);
        Assert.Equal(0, audit.HazardBreakdown.Flood.IncidentsCount);
        Assert.True(audit.RiskScore >= 7);
    }
}
