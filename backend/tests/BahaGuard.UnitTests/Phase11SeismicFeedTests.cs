using System.Net;
using System.Text;
using BahaGuard.Infrastructure.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace BahaGuard.UnitTests;

public class Phase11SeismicFeedTests
{
    [Fact]
    public async Task SeismicFeedService_ParsesGeoJsonAndCachesResults()
    {
        var sampleGeoJson = """
        {
          "type": "FeatureCollection",
          "features": [
            {
              "type": "Feature",
              "id": "us7000test1",
              "properties": {
                "mag": 5.6,
                "place": "12 km NE of Davao City, Philippines",
                "time": 1733800000000,
                "url": "https://earthquake.usgs.gov/earthquakes/eventpage/us7000test1",
                "title": "M 5.6 - 12 km NE of Davao City, Philippines"
              },
              "geometry": {
                "type": "Point",
                "coordinates": [125.61, 7.07, 18.4]
              }
            },
            {
              "type": "Feature",
              "id": "us7000test2",
              "properties": {
                "mag": 3.4,
                "place": "8 km W of Baguio, Philippines",
                "time": 1733700000000,
                "url": "https://earthquake.usgs.gov/earthquakes/eventpage/us7000test2",
                "title": "M 3.4 - 8 km W of Baguio, Philippines"
              },
              "geometry": {
                "type": "Point",
                "coordinates": [120.59, 16.41, 10.0]
              }
            }
          ]
        }
        """;

        var callCount = 0;
        var handler = new FakeHandler(_ =>
        {
            callCount++;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(sampleGeoJson, Encoding.UTF8, "application/json")
            };
        });

        var service = new SeismicFeedService(new HttpClient(handler), NullLogger<SeismicFeedService>.Instance);

        var first = await service.GetRecentPhilippineQuakesAsync(days: 7, minMagnitude: 3.0);
        var second = await service.GetRecentPhilippineQuakesAsync(days: 7, minMagnitude: 3.0);

        Assert.Equal(1, callCount); // Second call served from 5-minute cache
        Assert.Equal(2, first.Count);
        Assert.Equal(2, second.Count);
        Assert.Equal("us7000test1", first[0].Id);
        Assert.Equal(5.6, first[0].Magnitude);
        Assert.Equal(18.4, first[0].DepthKm);
        Assert.Equal("Strong", first[0].AlertLevel);
        Assert.Equal("Minor", first[1].AlertLevel);
    }

    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }
}
