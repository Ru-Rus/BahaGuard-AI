using System.Net;
using System.Net.Http.Json;
using BahaGuard.Application.DTOs;
using BahaGuard.Application.Interfaces;
using BahaGuard.Domain.Entities;
using BahaGuard.Infrastructure.Data;
using BahaGuard.Infrastructure.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using NetTopologySuite.Geometries;

namespace BahaGuard.UnitTests;

public class Phase13IntegrationTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;
    private readonly string _dbName = $"Phase13IntegrationDb_{Guid.NewGuid():N}";

    public Phase13IntegrationTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<DbContextOptions<BahaGuardDbContext>>();
                services.RemoveAll<BahaGuardDbContext>();
                services.RemoveAll<IBahaGuardDbContext>();

                // EF Core 9/10 registers IDbContextOptionsConfiguration<TContext> delegates
                var efConfigDescriptors = services
                    .Where(d => d.ServiceType.IsGenericType &&
                                d.ServiceType.GetGenericTypeDefinition().Name.StartsWith("IDbContextOptionsConfiguration", StringComparison.Ordinal))
                    .ToList();
                foreach (var descriptor in efConfigDescriptors)
                {
                    services.Remove(descriptor);
                }

                services.AddDbContext<BahaGuardDbContext>(opt => opt.UseInMemoryDatabase(_dbName));
                services.AddScoped<IBahaGuardDbContext>(sp => sp.GetRequiredService<BahaGuardDbContext>());

                // Stub external HTTP-backed services so integration tests are 100% deterministic offline
                var mockSeismic = new Mock<ISeismicFeedService>();
                mockSeismic
                    .Setup(s => s.GetRecentPhilippineQuakesAsync(It.IsAny<int>(), It.IsAny<double>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync([
                        new SeismicEventDto("eq1", "M 4.8 - Davao", "Davao", 4.8, 12.0, 7.07, 125.61, DateTimeOffset.UtcNow, "USGS", null, "Moderate")
                    ]);
                services.RemoveAll<ISeismicFeedService>();
                services.AddScoped<ISeismicFeedService>(_ => mockSeismic.Object);

                var mockWeather = new Mock<IPhWeatherService>();
                mockWeather
                    .Setup(w => w.GetPhilippineRegionalStatusAsync(It.IsAny<CancellationToken>()))
                    .ReturnsAsync([
                        new RegionalWeatherDto("NCR", "Metro Manila", 14.5995, 120.9842, 29.0, 12.5, 22.0, "Yellow Warning", DateTimeOffset.UtcNow)
                    ]);
                services.RemoveAll<IPhWeatherService>();
                services.AddScoped<IPhWeatherService>(_ => mockWeather.Object);

                var mockAdvisories = new Mock<IOfficialAdvisoryService>();
                mockAdvisories
                    .Setup(a => a.GetOfficialAdvisoriesAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync([
                        new OfficialAdvisoryDto("adv-1", "DOST-PAGASA", "Weather", "High", "Heavy Rainfall Warning #2", "Yellow warning over Metro Manila", DateTimeOffset.UtcNow, "https://pagasa.dost.gov.ph")
                    ]);
                services.RemoveAll<IOfficialAdvisoryService>();
                services.AddScoped<IOfficialAdvisoryService>(_ => mockAdvisories.Object);
            });
        });

        SeedSampleIncident();
    }

    private void SeedSampleIncident()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BahaGuardDbContext>();
        var now = DateTimeOffset.UtcNow;

        db.FloodReports.Add(new FloodReport
        {
            RawDescription = "MMDA: Waist-deep flood along España Blvd",
            ExtractedLocationName = "España Blvd",
            City = "Manila",
            Coordinates = new Point(120.9896, 14.6091) { SRID = 4326 },
            HazardType = "Flood",
            DepthCategory = "Waist",
            EstimatedDepthInches = 24,
            PassableMotorcycle = false,
            PassableSedan = false,
            PassableSuvJeepney = false,
            SeverityLevel = "Critical",
            SourceTier = "OfficialAgency",
            SourceName = "MMDA",
            IsTrending = true,
            TrendScore = 90m,
            Status = "Active",
            CreatedAt = now,
            ExpiresAt = now.AddHours(4)
        });
        db.SaveChanges();
    }

    [Fact]
    public async Task SummaryAnalyticsAndOpenDataExports_ReturnOkWithValidPayloads()
    {
        var client = _factory.CreateClient();

        var summaryRes = await client.GetAsync("/api/incidents/summary");
        Assert.Equal(HttpStatusCode.OK, summaryRes.StatusCode);
        var summary = await summaryRes.Content.ReadFromJsonAsync<IncidentSummaryDto>();
        Assert.NotNull(summary);
        Assert.Equal(1, summary!.TotalActive);

        var analyticsRes = await client.GetAsync("/api/incidents/analytics?days=7");
        Assert.Equal(HttpStatusCode.OK, analyticsRes.StatusCode);
        var analytics = await analyticsRes.Content.ReadFromJsonAsync<IncidentAnalyticsDto>();
        Assert.NotNull(analytics);
        Assert.Equal(100.0, analytics!.VerifiedPercentage);

        var geoJsonRes = await client.GetAsync("/api/incidents/export.geojson");
        Assert.Equal(HttpStatusCode.OK, geoJsonRes.StatusCode);
        var geoBody = await geoJsonRes.Content.ReadAsStringAsync();
        Assert.Contains("FeatureCollection", geoBody);
        Assert.Contains("Manila", geoBody);

        var csvRes = await client.GetAsync("/api/incidents/export.csv");
        Assert.Equal(HttpStatusCode.OK, csvRes.StatusCode);
        var csvBody = await csvRes.Content.ReadAsStringAsync();
        Assert.Contains("Id,HazardType,SeverityLevel", csvBody);
        Assert.Contains("Manila", csvBody);
    }

    [Fact]
    public async Task SheltersRouteCheckWeatherSeismicAdvisories_ReturnOk()
    {
        var client = _factory.CreateClient();

        var shelterRes = await client.GetAsync("/api/evacuation-centers/nearest-safe?lat=14.6091&lng=120.9896");
        Assert.Equal(HttpStatusCode.OK, shelterRes.StatusCode);
        var shelter = await shelterRes.Content.ReadFromJsonAsync<EvacuationCenterDto>();
        Assert.NotNull(shelter);
        Assert.True(shelter!.IsHazardFree);

        var routeRes = await client.PostAsJsonAsync("/api/routes/check", new RouteCheckRequestDto(
            StartLatitude: 14.6000,
            StartLongitude: 120.9800,
            EndLatitude: 14.6200,
            EndLongitude: 121.0000,
            VehicleType: "Sedan",
            BufferMeters: 500));
        Assert.Equal(HttpStatusCode.OK, routeRes.StatusCode);
        var routeCheck = await routeRes.Content.ReadFromJsonAsync<RouteCheckResponseDto>();
        Assert.NotNull(routeCheck);
        Assert.Equal("Avoid", routeCheck!.RiskLevel);

        var weatherRes = await client.GetAsync("/api/weather/ph-status");
        Assert.Equal(HttpStatusCode.OK, weatherRes.StatusCode);

        var seismicRes = await client.GetAsync("/api/seismic/recent");
        Assert.Equal(HttpStatusCode.OK, seismicRes.StatusCode);

        var advRes = await client.GetAsync("/api/advisories/official");
        Assert.Equal(HttpStatusCode.OK, advRes.StatusCode);
        var advisories = await advRes.Content.ReadFromJsonAsync<List<OfficialAdvisoryDto>>();
        Assert.NotNull(advisories);
        Assert.Single(advisories!);
    }

    [Fact]
    public async Task HelpBoard_EndToEnd_PersistsCreatesListsAndResolves()
    {
        var client = _factory.CreateClient();

        var createRes = await client.PostAsJsonAsync("/api/help-board", new CreateHelpRequestDto(
            Category: "Needs Supplies",
            Title: "Drinking water needed in Brgy. Santolan",
            Details: "15 families at covered court need potable water and blankets",
            City: "Pasig City",
            Urgency: "High"));
        Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
        var created = await createRes.Content.ReadFromJsonAsync<HelpRequestDto>();
        Assert.NotNull(created);

        var listRes = await client.GetAsync("/api/help-board?city=Pasig");
        Assert.Equal(HttpStatusCode.OK, listRes.StatusCode);
        var listed = await listRes.Content.ReadFromJsonAsync<List<HelpRequestDto>>();
        Assert.NotNull(listed);
        Assert.Contains(listed!, x => x.Id == created!.Id);

        var resolveRes = await client.PostAsync($"/api/help-board/{created!.Id}/resolve", null);
        Assert.Equal(HttpStatusCode.OK, resolveRes.StatusCode);

        var afterResolve = await client.GetFromJsonAsync<List<HelpRequestDto>>("/api/help-board?city=Pasig");
        Assert.NotNull(afterResolve);
        Assert.DoesNotContain(afterResolve!, x => x.Id == created.Id);
    }

    [Fact]
    public void OfficialAdvisoryService_ParsesOfficialRssAndFiltersNonAgencyItems()
    {
        var rssXml = """
        <rss version="2.0">
          <channel>
            <item>
              <title>PAGASA raises Orange Rainfall Warning over Metro Manila</title>
              <link>https://pagasa.dost.gov.ph/warning</link>
              <source>DOST-PAGASA</source>
              <pubDate>Fri, 11 Dec 2026 08:00:00 GMT</pubDate>
            </item>
            <item>
              <title>Random celebrity lifestyle blog post</title>
              <link>https://example.com/blog</link>
              <source>Random Blog</source>
            </item>
          </channel>
        </rss>
        """;

        var parsed = OfficialAdvisoryService.ParseOfficialRss(rssXml, DateTimeOffset.UtcNow);
        Assert.Single(parsed);
        Assert.Equal("DOST-PAGASA", parsed[0].Agency);
        Assert.Equal("High", parsed[0].Severity);
    }
}
