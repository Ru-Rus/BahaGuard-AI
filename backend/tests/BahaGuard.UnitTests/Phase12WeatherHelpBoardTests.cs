using System.Net;
using System.Text;
using BahaGuard.Application.DTOs;
using BahaGuard.Application.Services;
using BahaGuard.Infrastructure.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace BahaGuard.UnitTests;

public class Phase12WeatherHelpBoardTests
{
    [Fact]
    public async Task PhWeatherService_ParsesBatchResponseClassifiesRainfallAndCaches()
    {
        var sampleJson = """
        [
          { "current": { "temperature_2m": 28.4, "precipitation": 34.2, "wind_speed_10m": 42.1 } },
          { "current": { "temperature_2m": 18.0, "precipitation": 16.5, "wind_speed_10m": 25.0 } },
          { "current": { "temperature_2m": 27.1, "precipitation": 8.0, "wind_speed_10m": 18.2 } },
          { "current": { "temperature_2m": 30.2, "precipitation": 1.2, "wind_speed_10m": 11.0 } },
          { "current": { "temperature_2m": 29.0, "precipitation": 0.0, "wind_speed_10m": 9.5 } },
          { "current": { "temperature_2m": 31.1, "precipitation": 0.0, "wind_speed_10m": 7.0 } }
        ]
        """;

        var calls = 0;
        var handler = new FakeHandler(_ =>
        {
            calls++;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(sampleJson, Encoding.UTF8, "application/json")
            };
        });

        var service = new PhWeatherService(new HttpClient(handler), NullLogger<PhWeatherService>.Instance);

        var first = await service.GetPhilippineRegionalStatusAsync();
        var second = await service.GetPhilippineRegionalStatusAsync();

        Assert.Equal(1, calls);
        Assert.Equal(6, first.Count);
        Assert.Equal(6, second.Count);
        Assert.Equal("Red Warning", first[0].RainfallAlert);
        Assert.Equal("Orange Warning", first[1].RainfallAlert);
        Assert.Equal("Yellow Warning", first[2].RainfallAlert);
        Assert.Equal("Light Rain", first[3].RainfallAlert);
        Assert.Equal("Clear", first[4].RainfallAlert);
    }

    [Fact]
    public void HelpBoardService_SupportsCreateFilterResolveAndDelete()
    {
        var service = new HelpBoardService();

        var rescue = service.CreateRequest(new CreateHelpRequestDto(
            Category: "Needs Rescue",
            Title: "Family stranded on 2nd floor",
            Details: "3 adults and 2 kids in Tumana, water waist deep",
            City: "Marikina City",
            ContactInfo: "0917-000-0000",
            Urgency: "Critical"));

        var shelter = service.CreateRequest(new CreateHelpRequestDto(
            Category: "Offering Shelter",
            Title: "Dry hall open for evacuees",
            Details: "Space for 20 families with drinking water",
            City: "Quezon City",
            Urgency: "Normal"));

        var all = service.GetActiveRequests();
        Assert.Equal(2, all.Count);
        Assert.Equal(rescue.Id, all[0].Id); // Critical sorted first

        var onlyRescue = service.GetActiveRequests(category: "Needs Rescue", city: "Marikina");
        Assert.Single(onlyRescue);

        var resolved = service.ResolveRequest(rescue.Id);
        Assert.NotNull(resolved);
        Assert.Equal("Resolved", resolved!.Status);

        Assert.Single(service.GetActiveRequests());
        Assert.True(service.DeleteRequest(shelter.Id));
        Assert.Empty(service.GetActiveRequests());
    }

    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }
}
