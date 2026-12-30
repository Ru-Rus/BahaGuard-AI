using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using BahaGuard.Application.DTOs;
using BahaGuard.Application.Interfaces;
using Microsoft.Extensions.Logging;

namespace BahaGuard.Infrastructure.Services;

/// <summary>
/// Fetches structured live earthquake telemetry within the Philippine Area of Responsibility
/// (Lat 4.5..21.5, Lng 116.0..127.0) from the USGS GeoJSON Earthquake API with 5-minute caching.
/// </summary>
public class SeismicFeedService(
    HttpClient httpClient,
    ILogger<SeismicFeedService> logger) : ISeismicFeedService
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(5);
    private readonly ConcurrentDictionary<string, (DateTimeOffset CachedAt, IReadOnlyList<SeismicEventDto> Items)> _cache = new();

    public async Task<IReadOnlyList<SeismicEventDto>> GetRecentPhilippineQuakesAsync(
        int days = 7,
        double minMagnitude = 3.0,
        CancellationToken cancellationToken = default)
    {
        var effectiveDays = Math.Clamp(days, 1, 30);
        var effectiveMinMag = Math.Clamp(minMagnitude, 1.0, 9.0);
        var cacheKey = $"{effectiveDays}:{effectiveMinMag:0.0}";
        var now = DateTimeOffset.UtcNow;

        if (_cache.TryGetValue(cacheKey, out var cached) && (now - cached.CachedAt) < CacheTtl)
        {
            return cached.Items;
        }

        var startIso = now.AddDays(-effectiveDays).ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
        var url =
            $"https://earthquake.usgs.gov/fdsnws/event/1/query?format=geojson" +
            $"&starttime={Uri.EscapeDataString(startIso)}" +
            $"&minlatitude=4.5&maxlatitude=21.5&minlongitude=116.0&maxlongitude=127.0" +
            $"&minmagnitude={effectiveMinMag.ToString("0.0", CultureInfo.InvariantCulture)}" +
            $"&orderby=time&limit=50";

        try
        {
            using var response = await httpClient.GetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Seismic feed returned HTTP {StatusCode}.", (int)response.StatusCode);
                return [];
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

            var events = ParseGeoJson(doc.RootElement);
            _cache[cacheKey] = (now, events);
            return events;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Failed to retrieve live Philippine seismic feed.");
            return [];
        }
    }

    internal static IReadOnlyList<SeismicEventDto> ParseGeoJson(JsonElement root)
    {
        if (!root.TryGetProperty("features", out var features) || features.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var list = new List<SeismicEventDto>();

        foreach (var feature in features.EnumerateArray())
        {
            if (!feature.TryGetProperty("properties", out var props) ||
                !feature.TryGetProperty("geometry", out var geom))
            {
                continue;
            }

            if (!geom.TryGetProperty("coordinates", out var coords) ||
                coords.ValueKind != JsonValueKind.Array ||
                coords.GetArrayLength() < 2)
            {
                continue;
            }

            var lng = coords[0].GetDouble();
            var lat = coords[1].GetDouble();
            var depthKm = coords.GetArrayLength() >= 3 && coords[2].ValueKind == JsonValueKind.Number
                ? Math.Round(coords[2].GetDouble(), 1)
                : 10.0;

            var mag = props.TryGetProperty("mag", out var magEl) && magEl.ValueKind == JsonValueKind.Number
                ? Math.Round(magEl.GetDouble(), 1)
                : 0.0;

            var place = props.TryGetProperty("place", out var placeEl) && placeEl.ValueKind == JsonValueKind.String
                ? placeEl.GetString() ?? "Philippines"
                : "Philippines";

            var title = props.TryGetProperty("title", out var titleEl) && titleEl.ValueKind == JsonValueKind.String
                ? titleEl.GetString() ?? $"M {mag:0.0} - {place}"
                : $"M {mag:0.0} - {place}";

            var url = props.TryGetProperty("url", out var urlEl) && urlEl.ValueKind == JsonValueKind.String
                ? urlEl.GetString()
                : null;

            var timeMs = props.TryGetProperty("time", out var timeEl) && timeEl.ValueKind == JsonValueKind.Number
                ? timeEl.GetInt64()
                : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

            var id = feature.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String
                ? idEl.GetString() ?? Guid.NewGuid().ToString("N")
                : Guid.NewGuid().ToString("N");

            list.Add(new SeismicEventDto(
                Id: id,
                Title: title,
                Place: place,
                Magnitude: mag,
                DepthKm: depthKm,
                Latitude: lat,
                Longitude: lng,
                OccurredAtUtc: DateTimeOffset.FromUnixTimeMilliseconds(timeMs),
                Source: "USGS / PH Seismic Monitor",
                SourceUrl: url,
                AlertLevel: ClassifyAlertLevel(mag)));
        }

        return list.OrderByDescending(e => e.OccurredAtUtc).ToList();
    }

    internal static string ClassifyAlertLevel(double magnitude) => magnitude switch
    {
        >= 6.5 => "Major",
        >= 5.5 => "Strong",
        >= 4.5 => "Moderate",
        >= 3.5 => "Light",
        _ => "Minor"
    };
}
