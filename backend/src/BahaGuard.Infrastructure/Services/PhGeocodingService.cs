using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using BahaGuard.Application.Interfaces;
using Microsoft.Extensions.Logging;

namespace BahaGuard.Infrastructure.Services;

/// <summary>
/// Cached nationwide Philippine geocoding service combining:
/// 1. Fast built-in Philippine gazetteer (Metro Manila + Luzon, Visayas, Mindanao cities & key corridors)
/// 2. OpenStreetMap Nominatim API (countrycodes=ph) with in-memory caching and graceful offline fallback.
/// </summary>
public class PhGeocodingService : IPhGeocodingService
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<PhGeocodingService> _logger;

    private static readonly ConcurrentDictionary<string, IReadOnlyList<GeocodingResultDto>> SearchCache = new(StringComparer.OrdinalIgnoreCase);

    private static readonly (string[] Keywords, string DisplayName, string City, string Province, double Lat, double Lng)[] PhilippineGazetteer =
    [
        // --- Metro Manila (NCR) ---
        (["españa", "espana", "ust", "sampaloc"], "España Blvd (UST Basin), Sampaloc, Manila", "Manila", "Metro Manila", 14.6091, 120.9903),
        (["dapitan", "lacson"], "Dapitan St cor. Lacson Ave, Sampaloc, Manila", "Manila", "Metro Manila", 14.6115, 120.9918),
        (["taft", "pedro gil", "pgh", "ermita"], "Taft Ave cor. Pedro Gil St (PGH), Ermita, Manila", "Manila", "Metro Manila", 14.5776, 120.9886),
        (["dlsu", "vito cruz", "malate"], "Taft Ave cor. Vito Cruz (DLSU), Malate, Manila", "Manila", "Metro Manila", 14.5648, 120.9932),
        (["tondo", "divisoria"], "Tondo / Divisoria, Manila", "Manila", "Metro Manila", 14.6167, 120.9667),
        (["quiapo", "quezon blvd"], "Quezon Blvd (Quiapo), Manila", "Manila", "Metro Manila", 14.5990, 120.9842),
        (["blumentritt", "santa cruz", "rizal ave"], "Rizal Ave cor. Blumentritt, Santa Cruz, Manila", "Manila", "Metro Manila", 14.6225, 120.9830),
        (["santa mesa", "pup"], "Santa Mesa (PUP Basin), Manila", "Manila", "Metro Manila", 14.5985, 121.0110),
        (["araneta", "tatalon", "talayan", "quezon city"], "G. Araneta Ave, Quezon City", "Quezon City", "Metro Manila", 14.6200, 121.0135),
        (["katipunan", "ateneo", "loyola heights"], "Katipunan Ave, Quezon City", "Quezon City", "Metro Manila", 14.6400, 121.0750),
        (["cubao", "edsa cubao"], "EDSA Cubao, Quezon City", "Quezon City", "Metro Manila", 14.6190, 121.0510),
        (["marikina", "riverbanks", "tumana"], "Marikina City (Riverbanks / Sto. Niño)", "Marikina", "Metro Manila", 14.6350, 121.0960),
        (["makati", "ayala", "buendia", "gil puyat"], "Makati CBD / Ayala Ave, Makati", "Makati", "Metro Manila", 14.5547, 121.0244),
        (["bgc", "taguig", "bonifacio global city"], "Bonifacio Global City, Taguig", "Taguig", "Metro Manila", 14.5508, 121.0503),
        (["pasig", "ortigas", "c5", "bagong ilog"], "Pasig City / Ortigas Center", "Pasig", "Metro Manila", 14.5764, 121.0851),
        (["mandaluyong", "shaw", "maysilo"], "Mandaluyong City (Shaw / Maysilo)", "Mandaluyong", "Metro Manila", 14.5794, 121.0359),
        (["pasay", "moa", "baclaran"], "Pasay City", "Pasay", "Metro Manila", 14.5378, 121.0014),
        (["parañaque", "paranaque", "sucat", "bicutan"], "Parañaque City", "Parañaque", "Metro Manila", 14.4793, 121.0198),
        (["las piñas", "las pinas", "alabang-zapote"], "Las Piñas City", "Las Piñas", "Metro Manila", 14.4445, 120.9939),
        (["muntinlupa", "alabang"], "Alabang, Muntinlupa City", "Muntinlupa", "Metro Manila", 14.4167, 121.0419),
        (["caloocan", "monumento"], "Caloocan City (Monumento)", "Caloocan", "Metro Manila", 14.6570, 120.9839),
        (["malabon", "navotas", "valenzuela"], "CAMANAVA (Malabon / Valenzuela)", "Valenzuela", "Metro Manila", 14.6942, 120.9842),

        // --- Luzon (CAR, Region I–V) ---
        (["kennon", "kennon road"], "Kennon Road, Baguio City, Benguet", "Baguio", "Benguet", 16.3735, 120.6050),
        (["baguio", "session road"], "Baguio City, Benguet", "Baguio", "Benguet", 16.4023, 120.5960),
        (["benguet", "la trinidad", "halsema"], "La Trinidad / Halsema Highway, Benguet", "La Trinidad", "Benguet", 16.4550, 120.5875),
        (["antipolo", "sumulong", "rizal"], "Antipolo City, Rizal", "Antipolo", "Rizal", 14.5864, 121.1753),
        (["marilaque", "tanay", "baras"], "Marilaque Highway, Tanay, Rizal", "Tanay", "Rizal", 14.5600, 121.3500),
        (["cainta", "taytay"], "Cainta / Taytay, Rizal", "Cainta", "Rizal", 14.5786, 121.1222),
        (["bacoor", "aguinaldo highway"], "Bacoor City, Cavite", "Bacoor", "Cavite", 14.4590, 120.9550),
        (["imus", "dasmariñas", "dasmarinas", "cavite"], "Imus / Dasmariñas, Cavite", "Imus", "Cavite", 14.4297, 120.9367),
        (["tagaytay"], "Tagaytay City, Cavite", "Tagaytay", "Cavite", 14.1153, 120.9621),
        (["calamba", "sta. rosa", "santa rosa", "laguna", "san pedro", "biñan", "binan"], "Calamba / Sta. Rosa, Laguna", "Calamba", "Laguna", 14.2117, 121.1653),
        (["marilao", "meycauayan", "malolos", "bulacan", "bocaue"], "Marilao / Malolos, Bulacan", "Malolos", "Bulacan", 14.8433, 120.8114),
        (["san fernando", "angeles", "clark", "pampanga"], "San Fernando / Angeles, Pampanga", "San Fernando", "Pampanga", 15.0286, 120.6898),
        (["batangas", "lipa", "taal"], "Batangas City, Batangas", "Batangas City", "Batangas", 13.7565, 121.0583),
        (["legazpi", "albay", "mayon", "daraga"], "Legazpi City, Albay", "Legazpi", "Albay", 13.1391, 123.7438),
        (["naga", "camarines sur", "bicol"], "Naga City, Camarines Sur", "Naga", "Camarines Sur", 13.6218, 123.1948),
        (["dagupan", "pangasinan"], "Dagupan City, Pangasinan", "Dagupan", "Pangasinan", 16.0433, 120.3333),
        (["laoag", "ilocos norte", "vigan"], "Laoag City, Ilocos Norte", "Laoag", "Ilocos Norte", 18.1960, 120.5927),
        (["tuguegarao", "cagayan", "isabela"], "Tuguegarao City, Cagayan", "Tuguegarao", "Cagayan", 17.6132, 121.7270),
        (["olongapo", "subic", "zambales"], "Olongapo City / Subic, Zambales", "Olongapo", "Zambales", 14.8386, 120.2842),
        (["lucena", "quezon province"], "Lucena City, Quezon", "Lucena", "Quezon", 13.9373, 121.6174),

        // --- Visayas ---
        (["cebu", "cebu city", "colon", "mandaue", "lapu-lapu"], "Cebu City, Cebu", "Cebu City", "Cebu", 10.3157, 123.8854),
        (["iloilo", "iloilo city"], "Iloilo City, Iloilo", "Iloilo City", "Iloilo", 10.7202, 122.5621),
        (["bacolod", "negros occidental"], "Bacolod City, Negros Occidental", "Bacolod", "Negros Occidental", 10.6765, 122.9509),
        (["tacloban", "leyte"], "Tacloban City, Leyte", "Tacloban", "Leyte", 11.2447, 125.0037),
        (["dumaguete", "negros oriental"], "Dumaguete City, Negros Oriental", "Dumaguete", "Negros Oriental", 9.3068, 123.3054),
        (["bohol", "tagbilaran"], "Tagbilaran City, Bohol", "Tagbilaran", "Bohol", 9.6500, 123.8500),

        // --- Mindanao ---
        (["davao", "davao city"], "Davao City, Davao del Sur", "Davao City", "Davao del Sur", 7.0731, 125.6128),
        (["cagayan de oro", "cdo", "misamis oriental"], "Cagayan de Oro City, Misamis Oriental", "Cagayan de Oro", "Misamis Oriental", 8.4542, 124.6319),
        (["zamboanga", "zamboanga city"], "Zamboanga City, Zamboanga del Sur", "Zamboanga City", "Zamboanga del Sur", 6.9214, 122.0790),
        (["general santos", "gensan", "south cotabato"], "General Santos City, South Cotabato", "General Santos", "South Cotabato", 6.1164, 125.1716),
        (["butuan", "agusan"], "Butuan City, Agusan del Norte", "Butuan", "Agusan del Norte", 8.9475, 125.5406),
        (["iligan", "lanao"], "Iligan City, Lanao del Norte", "Iligan", "Lanao del Norte", 8.2280, 124.2452),
        (["surigao"], "Surigao City, Surigao del Norte", "Surigao City", "Surigao del Norte", 9.7890, 125.4950),
        (["cotabato"], "Cotabato City, Maguindanao", "Cotabato City", "Maguindanao", 7.2236, 124.2464)
    ];

    public PhGeocodingService(HttpClient httpClient, ILogger<PhGeocodingService> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    public async Task<GeocodingResultDto?> ResolveAsync(string query, CancellationToken cancellationToken = default)
    {
        var results = await SearchAsync(query, limit: 1, cancellationToken);
        return results.Count > 0 ? results[0] : null;
    }

    public async Task<IReadOnlyList<GeocodingResultDto>> SearchAsync(
        string query,
        int limit = 5,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return [];
        }

        var trimmed = query.Trim();
        var effectiveLimit = Math.Clamp(limit, 1, 10);
        var cacheKey = $"{trimmed.ToLowerInvariant()}|{effectiveLimit}";

        if (SearchCache.TryGetValue(cacheKey, out var cached))
        {
            return cached;
        }

        // 1. Instant local Philippine gazetteer match
        var localMatches = SearchLocalGazetteer(trimmed, effectiveLimit);
        if (localMatches.Count > 0)
        {
            SearchCache[cacheKey] = localMatches;
            return localMatches;
        }

        // 2. Live OpenStreetMap Nominatim fallback scoped to the Philippines
        try
        {
            var encodedQuery = Uri.EscapeDataString(trimmed);
            var url = $"https://nominatim.openstreetmap.org/search?q={encodedQuery}&countrycodes=ph&format=json&addressdetails=1&limit={effectiveLimit}";

            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Add("User-Agent", "BahaGuard-AI-Geocoder/1.0 (+https://bahaguard.ai)");

            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                var json = await response.Content.ReadAsStringAsync(cancellationToken);
                var nominatimResults = ParseNominatimJson(json);
                if (nominatimResults.Count > 0)
                {
                    SearchCache[cacheKey] = nominatimResults;
                    return nominatimResults;
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Nominatim geocoding fallback failed for query '{Query}'.", trimmed);
        }

        return [];
    }

    public static IReadOnlyList<GeocodingResultDto> SearchLocalGazetteer(string query, int limit = 5)
    {
        var lower = query.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(lower)) return [];

        var results = new List<GeocodingResultDto>();
        foreach (var entry in PhilippineGazetteer)
        {
            bool matched = entry.Keywords.Any(k => lower.Contains(k) || k.Contains(lower))
                || entry.DisplayName.ToLowerInvariant().Contains(lower)
                || entry.City.ToLowerInvariant().Contains(lower)
                || entry.Province.ToLowerInvariant().Contains(lower);

            if (matched)
            {
                results.Add(new GeocodingResultDto(
                    DisplayName: entry.DisplayName,
                    City: entry.City,
                    Province: entry.Province,
                    Latitude: entry.Lat,
                    Longitude: entry.Lng,
                    Source: "PHGazetteer"
                ));

                if (results.Count >= limit) break;
            }
        }

        return results;
    }

    public static IReadOnlyList<GeocodingResultDto> ParseNominatimJson(string json)
    {
        var results = new List<GeocodingResultDto>();
        if (string.IsNullOrWhiteSpace(json)) return results;

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return results;

            foreach (var item in doc.RootElement.EnumerateArray())
            {
                var displayName = item.TryGetProperty("display_name", out var dn) ? dn.GetString() : null;
                var latStr = item.TryGetProperty("lat", out var latEl) ? latEl.GetString() : null;
                var lonStr = item.TryGetProperty("lon", out var lonEl) ? lonEl.GetString() : null;

                if (string.IsNullOrWhiteSpace(displayName) ||
                    !double.TryParse(latStr, NumberStyles.Float, CultureInfo.InvariantCulture, out var lat) ||
                    !double.TryParse(lonStr, NumberStyles.Float, CultureInfo.InvariantCulture, out var lon))
                {
                    continue;
                }

                string city = "Philippines";
                string? province = null;
                if (item.TryGetProperty("address", out var addr) && addr.ValueKind == JsonValueKind.Object)
                {
                    if (addr.TryGetProperty("city", out var c)) city = c.GetString() ?? city;
                    else if (addr.TryGetProperty("town", out var t)) city = t.GetString() ?? city;
                    else if (addr.TryGetProperty("municipality", out var m)) city = m.GetString() ?? city;

                    if (addr.TryGetProperty("state", out var s)) province = s.GetString();
                    else if (addr.TryGetProperty("province", out var p)) province = p.GetString();
                }

                results.Add(new GeocodingResultDto(
                    DisplayName: displayName,
                    City: city,
                    Province: province,
                    Latitude: lat,
                    Longitude: lon,
                    Source: "Nominatim"
                ));
            }
        }
        catch
        {
            // Ignore malformed JSON
        }

        return results;
    }
}
