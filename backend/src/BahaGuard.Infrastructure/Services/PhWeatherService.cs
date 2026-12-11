using System.Globalization;
using System.Text.Json;
using BahaGuard.Application.DTOs;
using BahaGuard.Application.Interfaces;
using Microsoft.Extensions.Logging;

namespace BahaGuard.Infrastructure.Services;

/// <summary>
/// Fetches live precipitation, wind, and temperature telemetry for 6 major Philippine regional hubs
/// via a single batched Open-Meteo API request with 10-minute in-memory caching.
/// </summary>
public class PhWeatherService(
    HttpClient httpClient,
    ILogger<PhWeatherService> logger) : IPhWeatherService
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(10);
    private readonly SemaphoreSlim _lock = new(1, 1);
    private DateTimeOffset _cachedAt = DateTimeOffset.MinValue;
    private IReadOnlyList<RegionalWeatherDto> _cached = [];

    private sealed record Hub(string Region, string City, double Lat, double Lng);

    private static readonly IReadOnlyList<Hub> Hubs =
    [
        new("NCR", "Metro Manila", 14.5995, 120.9842),
        new("CAR", "Baguio City", 16.4023, 120.5960),
        new("Region V", "Legazpi, Albay", 13.1391, 123.7438),
        new("Region VII", "Cebu City", 10.3157, 123.8854),
        new("Region VIII", "Tacloban City", 11.2447, 125.0038),
        new("Region XI", "Davao City", 7.1907, 125.4553)
    ];

    public async Task<IReadOnlyList<RegionalWeatherDto>> GetPhilippineRegionalStatusAsync(
        CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        if (_cached.Count > 0 && (now - _cachedAt) < CacheTtl)
        {
            return _cached;
        }

        await _lock.WaitAsync(cancellationToken);
        try
        {
            now = DateTimeOffset.UtcNow;
            if (_cached.Count > 0 && (now - _cachedAt) < CacheTtl)
            {
                return _cached;
            }

            var lats = string.Join(",", Hubs.Select(h => h.Lat.ToString("0.0000", CultureInfo.InvariantCulture)));
            var lngs = string.Join(",", Hubs.Select(h => h.Lng.ToString("0.0000", CultureInfo.InvariantCulture)));
            var url = $"https://api.open-meteo.com/v1/forecast?latitude={lats}&longitude={lngs}&current=temperature_2m,precipitation,wind_speed_10m&timezone=Asia%2FManila";

            using var response = await httpClient.GetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Open-Meteo weather API returned HTTP {StatusCode}.", (int)response.StatusCode);
                return _cached;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

            var parsed = ParseBatchResponse(doc.RootElement, now);
            if (parsed.Count > 0)
            {
                _cached = parsed;
                _cachedAt = now;
            }

            return _cached;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Failed to retrieve live PH weather telemetry.");
            return _cached;
        }
        finally
        {
            _lock.Release();
        }
    }

    internal static IReadOnlyList<RegionalWeatherDto> ParseBatchResponse(JsonElement root, DateTimeOffset now)
    {
        var items = new List<RegionalWeatherDto>();
        if (root.ValueKind == JsonValueKind.Array)
        {
            var idx = 0;
            foreach (var elem in root.EnumerateArray())
            {
                if (idx >= Hubs.Count) break;
                items.Add(ParseSingle(elem, Hubs[idx], now));
                idx++;
            }
        }
        else if (root.ValueKind == JsonValueKind.Object)
        {
            items.Add(ParseSingle(root, Hubs[0], now));
        }

        return items;
    }

    private static RegionalWeatherDto ParseSingle(JsonElement elem, Hub hub, DateTimeOffset now)
    {
        double temp = 29.0, precip = 0.0, wind = 0.0;
        if (elem.TryGetProperty("current", out var current) && current.ValueKind == JsonValueKind.Object)
        {
            if (current.TryGetProperty("temperature_2m", out var t) && t.ValueKind == JsonValueKind.Number)
                temp = Math.Round(t.GetDouble(), 1);
            if (current.TryGetProperty("precipitation", out var p) && p.ValueKind == JsonValueKind.Number)
                precip = Math.Round(p.GetDouble(), 1);
            if (current.TryGetProperty("wind_speed_10m", out var w) && w.ValueKind == JsonValueKind.Number)
                wind = Math.Round(w.GetDouble(), 1);
        }

        return new RegionalWeatherDto(
            Region: hub.Region,
            City: hub.City,
            Latitude: hub.Lat,
            Longitude: hub.Lng,
            TemperatureC: temp,
            PrecipitationMm: precip,
            WindKmh: wind,
            RainfallAlert: ClassifyRainfallAlert(precip),
            UpdatedAtUtc: now);
    }

    internal static string ClassifyRainfallAlert(double precipitationMmPerHr) => precipitationMmPerHr switch
    {
        >= 30.0 => "Red Warning",
        >= 15.0 => "Orange Warning",
        >= 7.5 => "Yellow Warning",
        >= 0.5 => "Light Rain",
        _ => "Clear"
    };
}
