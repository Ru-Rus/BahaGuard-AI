using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using BahaGuard.Application.DTOs;
using BahaGuard.Application.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BahaGuard.Infrastructure.AI;

/// <summary>
/// Extracts structured street flood incidents, water depth, and passability from raw news alerts and official bulletins.
/// Uses Gemini 2.5 Flash Structured Outputs when available, with resilient local NLP fallback.
/// </summary>
public class NewsFloodExtractor : INewsFloodExtractor
{
    private readonly HttpClient _httpClient;
    private readonly GeminiOptions _geminiOptions;
    private readonly ILogger<NewsFloodExtractor> _logger;
    private readonly string _effectiveApiKey;

    private static readonly (string Keyword, string Name, string City, string Barangay, double Lat, double Lng)[] ManilaKnownHotspots =
    [
        ("españa", "España Blvd (UST Basin)", "Manila", "Sampaloc", 14.6091, 120.9903),
        ("ust", "UST España / Dapitan Corridor", "Manila", "Sampaloc", 14.6091, 120.9903),
        ("dapitan", "Dapitan St cor. Lacson Ave", "Manila", "Sampaloc", 14.6115, 120.9918),
        ("lacson", "Lacson Ave cor. España Blvd", "Manila", "Sampaloc", 14.6095, 120.9905),
        ("pedro gil", "Taft Ave cor. Pedro Gil St", "Manila", "Ermita", 14.5776, 120.9886),
        ("taft", "Taft Ave (PGH / UN Ave Corridor)", "Manila", "Ermita", 14.5702, 120.9915),
        ("dlsu", "Taft Ave cor. Vito Cruz (DLSU)", "Manila", "Malate", 14.5648, 120.9932),
        ("vito cruz", "Vito Cruz cor. Taft Ave", "Manila", "Malate", 14.5648, 120.9932),
        ("quiapo", "Quezon Blvd (Quiapo Underpass)", "Manila", "Quiapo", 14.5990, 120.9842),
        ("blumentritt", "Rizal Ave cor. Blumentritt St", "Manila", "Santa Cruz", 14.6225, 120.9830),
        ("tayuman", "Rizal Ave cor. Tayuman St", "Manila", "Santa Cruz", 14.6190, 120.9825),
        ("santa mesa", "Santa Mesa (PUP Basin / Teresa St)", "Manila", "Santa Mesa", 14.5985, 121.0110),
        ("pup", "PUP Main Campus (Anonas St)", "Manila", "Santa Mesa", 14.5985, 121.0110),
        ("araneta", "Araneta Ave cor. E. Rodriguez", "Quezon City", "Tatalon", 14.6200, 121.0135),
        ("talayan", "Araneta Ave near Talayan Creek", "Quezon City", "Talayan", 14.6300, 121.0120),
        ("katipunan", "Katipunan Ave near Ateneo / Miriam", "Quezon City", "Loyola Heights", 14.6400, 121.0750),
        ("edsa", "EDSA Ortigas / Megamall Corridor", "Mandaluyong", "Wack-Wack", 14.5840, 121.0560),
        ("c5", "C5 Bagong Ilog Flyover", "Pasig", "Bagong Ilog", 14.5680, 121.0650),
        ("marikina", "Marikina Riverbanks / Sto. Niño", "Marikina", "Sto. Niño", 14.6350, 121.0960),
        ("buendia", "Gil Puyat Ave (Buendia) cor. Taft", "Pasay", "San Isidro", 14.5540, 120.9960),
        ("tondo", "Tondo / Divisoria District", "Manila", "Tondo", 14.6167, 120.9667),
        ("kennon", "Kennon Road", "Baguio", "Camp 7", 16.3735, 120.6050),
        ("baguio", "Baguio City Proper", "Baguio", "Session Road", 16.4023, 120.5960),
        ("benguet", "Halsema Highway, Benguet", "La Trinidad", "Poblacion", 16.4550, 120.5875),
        ("antipolo", "Sumulong Highway, Antipolo", "Antipolo", "San Roque", 14.5864, 121.1753),
        ("marilaque", "Marilaque Highway, Tanay", "Tanay", "Sampaloc", 14.5600, 121.3500),
        ("bacoor", "Aguinaldo Highway, Bacoor", "Bacoor", "Talaba", 14.4590, 120.9550),
        ("cavite", "Cavite Coastal / Aguinaldo Corridor", "Imus", "Tanzang Luma", 14.4297, 120.9367),
        ("bulacan", "MacArthur Highway, Marilao", "Marilao", "Ibayo", 14.7580, 120.9480),
        ("cebu", "Cebu City Metro Corridor", "Cebu City", "Colon", 10.3157, 123.8854),
        ("davao", "Davao City Downtown", "Davao City", "Poblacion", 7.0731, 125.6128),
        ("albay", "Legazpi City / Mayon Corridor", "Legazpi", "Old Albay", 13.1391, 123.7438),
        ("iloilo", "Iloilo City Proper", "Iloilo City", "City Proper", 10.7202, 122.5621),
        ("cagayan de oro", "Cagayan de Oro River Corridor", "Cagayan de Oro", "Carmen", 8.4542, 124.6319),
        ("batangas", "Batangas City Port / Diversion Rd", "Batangas City", "Poblacion", 13.7565, 121.0583),
        ("pampanga", "MacArthur Highway, San Fernando", "San Fernando", "Dolores", 15.0286, 120.6898)
    ];

    public NewsFloodExtractor(
        HttpClient httpClient,
        IOptions<GeminiOptions> geminiOptions,
        IConfiguration configuration,
        ILogger<NewsFloodExtractor> logger)
    {
        _httpClient = httpClient;
        _geminiOptions = geminiOptions.Value;
        _logger = logger;

        _effectiveApiKey = !string.IsNullOrWhiteSpace(_geminiOptions.ApiKey)
            ? _geminiOptions.ApiKey
            : configuration["GEMINI_API_KEY"]
              ?? configuration["Google:ApiKey"]
              ?? configuration["Gemini:ApiKey"]
              ?? string.Empty;
    }

    public async Task<ExtractedNewsFloodDto?> ExtractFloodIncidentAsync(
        NewsAlertItem item,
        CancellationToken cancellationToken = default)
    {
        var combinedText = $"{item.Title} {item.Description}".Trim();
        if (string.IsNullOrWhiteSpace(combinedText)) return null;

        // If Gemini API is configured, use Gemini 2.5 Flash Structured Outputs
        if (!string.IsNullOrWhiteSpace(_effectiveApiKey))
        {
            try
            {
                var geminiResult = await ExtractWithGeminiAsync(item, combinedText, cancellationToken);
                if (geminiResult != null) return geminiResult;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Gemini extraction failed for news item '{Title}'. Using local NLP rules.", item.Title);
            }
        }

        // Local rules fallback
        return ExtractUsingLocalRules(item, combinedText);
    }

    private async Task<ExtractedNewsFloodDto?> ExtractWithGeminiAsync(
        NewsAlertItem item,
        string combinedText,
        CancellationToken cancellationToken)
    {
        var model = string.IsNullOrWhiteSpace(_geminiOptions.Model) ? "gemini-3.5-flash-lite" : _geminiOptions.Model;
        var url = $"{_geminiOptions.BaseUrl.TrimEnd('/')}/models/{model}:generateContent?key={_effectiveApiKey}";

        var prompt = $"""
            You are a nationwide Philippine emergency dispatch and multi-hazard incident extraction specialist.
            Analyze the following news advisory or official bulletin:
            Title: "{item.Title}"
            Description: "{item.Description}"
            Source: "{item.Source}"

            Instructions:
            1. Determine whether this advisory explicitly reports an active, ongoing, or imminent hazard incident at a specific road, barangay, city, or province in the Philippines:
               - Flood (baha, waterlogging, flash flood)
               - Fire (sunog, BFP fire alarm, residential/commercial fire)
               - Landslide (pagguho ng lupa, mudslide, rockslide)
               - Earthquake (lindol, PHIVOLCS earthquake bulletin)
               - Roadblock (fallen trees, debris, collapsed bridge/road closure)
            2. If it is only a general weather forecast, class/work suspension without a specific hazard location, fire drill, or non-hazard news, set isFloodIncident=false.
            3. If it IS an active hazard incident, set isFloodIncident=true, classify hazardType and severityLevel (Low, Moderate, High, Critical), extract exact locationName, city, barangay, GPS coordinates (Latitude, Longitude) in the Philippines, and hazard-specific fields (estimatedDepthInches & depthCategory for Flood; fireAlarmLevel for Fire; magnitude for Earthquake; isRoadBlocked for all hazards).
            4. Provide a concise factual summary and set confidenceScore (0.90 to 0.98 for official agencies like PAGASA/MMDA/PHIVOLCS/BFP/NDRRMC, 0.85 to 0.92 for accredited news).
            """;

        var schemaObj = new JsonObject
        {
            ["type"] = "OBJECT",
            ["properties"] = new JsonObject
            {
                ["isFloodIncident"] = new JsonObject { ["type"] = "BOOLEAN" },
                ["hazardType"] = new JsonObject
                {
                    ["type"] = "STRING",
                    ["enum"] = new JsonArray { "Flood", "Fire", "Landslide", "Earthquake", "Roadblock" }
                },
                ["severityLevel"] = new JsonObject
                {
                    ["type"] = "STRING",
                    ["enum"] = new JsonArray { "Low", "Moderate", "High", "Critical" }
                },
                ["fireAlarmLevel"] = new JsonObject { ["type"] = "STRING", ["nullable"] = true },
                ["magnitude"] = new JsonObject { ["type"] = "NUMBER", ["nullable"] = true },
                ["isRoadBlocked"] = new JsonObject { ["type"] = "BOOLEAN" },
                ["locationName"] = new JsonObject { ["type"] = "STRING" },
                ["city"] = new JsonObject { ["type"] = "STRING" },
                ["barangay"] = new JsonObject { ["type"] = "STRING" },
                ["latitude"] = new JsonObject { ["type"] = "NUMBER" },
                ["longitude"] = new JsonObject { ["type"] = "NUMBER" },
                ["estimatedDepthInches"] = new JsonObject { ["type"] = "INTEGER" },
                ["depthCategory"] = new JsonObject
                {
                    ["type"] = "STRING",
                    ["enum"] = new JsonArray { "Dry", "Gutter", "HalfTire", "Knee", "Waist", "ChestPlus" }
                },
                ["passableMotorcycle"] = new JsonObject { ["type"] = "BOOLEAN" },
                ["passableSedan"] = new JsonObject { ["type"] = "BOOLEAN" },
                ["passableSuvJeepney"] = new JsonObject { ["type"] = "BOOLEAN" },
                ["confidenceScore"] = new JsonObject { ["type"] = "NUMBER" },
                ["summary"] = new JsonObject { ["type"] = "STRING" }
            },
            ["required"] = new JsonArray
            {
                "isFloodIncident",
                "hazardType",
                "severityLevel",
                "isRoadBlocked",
                "locationName",
                "city",
                "latitude",
                "longitude",
                "estimatedDepthInches",
                "depthCategory",
                "passableMotorcycle",
                "passableSedan",
                "passableSuvJeepney",
                "confidenceScore",
                "summary"
            }
        };

        var requestBody = new JsonObject
        {
            ["contents"] = new JsonArray
            {
                new JsonObject
                {
                    ["parts"] = new JsonArray
                    {
                        new JsonObject { ["text"] = prompt }
                    }
                }
            },
            ["generationConfig"] = new JsonObject
            {
                ["temperature"] = 0.1,
                ["responseMimeType"] = "application/json",
                ["responseSchema"] = schemaObj
            }
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(requestBody.ToJsonString(), Encoding.UTF8, "application/json")
        };

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        var jsonString = await response.Content.ReadAsStringAsync(cancellationToken);
        using var doc = JsonDocument.Parse(jsonString);

        var candidate = doc.RootElement
            .GetProperty("candidates")[0]
            .GetProperty("content")
            .GetProperty("parts")[0]
            .GetProperty("text")
            .GetString();

        if (string.IsNullOrWhiteSpace(candidate)) return null;

        using var structuredDoc = JsonDocument.Parse(candidate);
        var root = structuredDoc.RootElement;

        bool isIncident = root.GetProperty("isFloodIncident").GetBoolean();
        if (!isIncident) return null;

        var sourceDomain = ExtractDomain(item.Link);
        var sourceTier = ClassifySourceTier(item.Source, sourceDomain);

        return new ExtractedNewsFloodDto(
            IsFloodIncident: true,
            LocationName: root.GetProperty("locationName").GetString() ?? item.Title,
            City: root.TryGetProperty("city", out var cityEl) ? cityEl.GetString() ?? "Manila" : "Manila",
            Barangay: root.TryGetProperty("barangay", out var brgyEl) ? brgyEl.GetString() : null,
            Latitude: root.GetProperty("latitude").GetDouble(),
            Longitude: root.GetProperty("longitude").GetDouble(),
            EstimatedDepthInches: root.GetProperty("estimatedDepthInches").GetInt32(),
            DepthCategory: root.GetProperty("depthCategory").GetString() ?? "Dry",
            PassableMotorcycle: root.GetProperty("passableMotorcycle").GetBoolean(),
            PassableSedan: root.GetProperty("passableSedan").GetBoolean(),
            PassableSuvJeepney: root.GetProperty("passableSuvJeepney").GetBoolean(),
            ConfidenceScore: (decimal)root.GetProperty("confidenceScore").GetDouble(),
            Source: item.Source,
            Summary: root.GetProperty("summary").GetString() ?? item.Description,
            HazardType: root.TryGetProperty("hazardType", out var hzEl) ? hzEl.GetString() ?? "Flood" : "Flood",
            SeverityLevel: root.TryGetProperty("severityLevel", out var sevEl) ? sevEl.GetString() ?? "Moderate" : "Moderate",
            FireAlarmLevel: root.TryGetProperty("fireAlarmLevel", out var alarmEl) && alarmEl.ValueKind == JsonValueKind.String ? alarmEl.GetString() : null,
            Magnitude: root.TryGetProperty("magnitude", out var magEl) && magEl.ValueKind == JsonValueKind.Number ? magEl.GetDouble() : null,
            IsRoadBlocked: root.TryGetProperty("isRoadBlocked", out var blkEl) && blkEl.ValueKind == JsonValueKind.True,
            SourceTier: sourceTier,
            SourceDomain: sourceDomain,
            SourceUrl: item.Link
        );
    }

    /// <summary>
    /// Fast and robust rule-based multi-hazard extractor for nationwide Philippine alerts.
    /// Matches Flood, Fire, Landslide, Earthquake, and Roadblock indicators and landmark coordinates.
    /// </summary>
    public static ExtractedNewsFloodDto? ExtractUsingLocalRules(NewsAlertItem item, string combinedText)
    {
        var lower = combinedText.ToLowerInvariant();

        // Filter out fire drills or purely administrative notices
        if (lower.Contains("fire drill") || lower.Contains("earthquake drill") || lower.Contains("shake drill"))
        {
            return null;
        }

        // 1. Identify Hazard Type
        bool hasFireKeyword = lower.Contains("sunog") || lower.Contains("fire alarm") || lower.Contains("task force alpha")
            || lower.Contains("task force bravo") || lower.Contains("1st alarm") || lower.Contains("2nd alarm")
            || lower.Contains("3rd alarm") || lower.Contains("4th alarm") || lower.Contains("5th alarm")
            || lower.Contains("general alarm") || lower.Contains("residential fire") || lower.Contains("warehouse fire")
            || lower.Contains("bfp");

        bool hasLandslideKeyword = lower.Contains("landslide") || lower.Contains("pagguho") || lower.Contains("mudslide")
            || lower.Contains("rockslide") || lower.Contains("soil erosion");

        bool hasEarthquakeKeyword = lower.Contains("earthquake") || lower.Contains("lindol") || lower.Contains("phivolcs")
            || lower.Contains("magnitude") || lower.Contains("aftershock");

        bool hasRoadblockKeyword = lower.Contains("fallen tree") || lower.Contains("natumbang puno")
            || lower.Contains("collapsed bridge") || lower.Contains("road closure") || lower.Contains("roadblock");

        bool hasFloodKeyword = lower.Contains("baha") || lower.Contains("flood") || lower.Contains("submerged")
            || lower.Contains("waterlogged") || lower.Contains("impassable") || lower.Contains("lubog")
            || lower.Contains("gutter") || lower.Contains("knee-deep") || lower.Contains("waist-deep")
            || lower.Contains("tire-deep") || lower.Contains("half-tire");

        if (!hasFloodKeyword && !hasFireKeyword && !hasLandslideKeyword && !hasEarthquakeKeyword && !hasRoadblockKeyword)
        {
            return null;
        }

        // 2. Identify Philippine Landmark / Hotspot
        var matchedHotspot = ManilaKnownHotspots.FirstOrDefault(h => lower.Contains(h.Keyword));
        string city = matchedHotspot != default ? matchedHotspot.City : "Manila";
        string? barangay = matchedHotspot != default ? matchedHotspot.Barangay : null;
        double lat = matchedHotspot != default ? matchedHotspot.Lat : 14.5995;
        double lng = matchedHotspot != default ? matchedHotspot.Lng : 120.9842;

        var sourceDomain = ExtractDomain(item.Link);
        var sourceTier = ClassifySourceTier(item.Source, sourceDomain);
        decimal confidence = sourceTier == "OfficialAgency" ? 0.96m : 0.90m;
        string summary = string.IsNullOrWhiteSpace(item.Description) ? item.Title : item.Description;

        // 3. Branch by Hazard Type
        if (hasFireKeyword)
        {
            var (alarm, severity) = ExtractFireAlarm(lower);
            bool roadBlocked = severity is "High" or "Critical" || lower.Contains("impassable") || lower.Contains("closed");
            string locName = matchedHotspot != default ? matchedHotspot.Name : "Reported Fire Zone";

            return new ExtractedNewsFloodDto(
                IsFloodIncident: true,
                LocationName: locName,
                City: city,
                Barangay: barangay,
                Latitude: lat,
                Longitude: lng,
                EstimatedDepthInches: 0,
                DepthCategory: "Dry",
                PassableMotorcycle: !roadBlocked,
                PassableSedan: !roadBlocked,
                PassableSuvJeepney: !roadBlocked,
                ConfidenceScore: confidence,
                Source: item.Source,
                Summary: summary,
                HazardType: "Fire",
                SeverityLevel: severity,
                FireAlarmLevel: alarm,
                Magnitude: null,
                IsRoadBlocked: roadBlocked,
                SourceTier: sourceTier,
                SourceDomain: sourceDomain,
                SourceUrl: item.Link
            );
        }

        if (hasLandslideKeyword)
        {
            bool isCritical = lower.Contains("impassable") || lower.Contains("not passable") || lower.Contains("closed") || lower.Contains("buried");
            string locName = matchedHotspot != default ? matchedHotspot.Name : "Reported Landslide Zone";

            return new ExtractedNewsFloodDto(
                IsFloodIncident: true,
                LocationName: locName,
                City: city,
                Barangay: barangay,
                Latitude: lat,
                Longitude: lng,
                EstimatedDepthInches: 0,
                DepthCategory: "Dry",
                PassableMotorcycle: false,
                PassableSedan: false,
                PassableSuvJeepney: false,
                ConfidenceScore: confidence,
                Source: item.Source,
                Summary: summary,
                HazardType: "Landslide",
                SeverityLevel: isCritical ? "Critical" : "High",
                FireAlarmLevel: null,
                Magnitude: null,
                IsRoadBlocked: true,
                SourceTier: sourceTier,
                SourceDomain: sourceDomain,
                SourceUrl: item.Link
            );
        }

        if (hasEarthquakeKeyword)
        {
            double? mag = TaglishNormalizer.ExtractMagnitude(combinedText);
            string severity = mag switch
            {
                >= 6.0 => "Critical",
                >= 5.0 => "High",
                >= 4.0 => "Moderate",
                _ => "Moderate"
            };
            bool roadBlocked = lower.Contains("damaged") || lower.Contains("collapsed") || lower.Contains("closed");
            string locName = matchedHotspot != default ? matchedHotspot.Name : "Reported Earthquake Area";

            return new ExtractedNewsFloodDto(
                IsFloodIncident: true,
                LocationName: locName,
                City: city,
                Barangay: barangay,
                Latitude: lat,
                Longitude: lng,
                EstimatedDepthInches: 0,
                DepthCategory: "Dry",
                PassableMotorcycle: !roadBlocked,
                PassableSedan: !roadBlocked,
                PassableSuvJeepney: !roadBlocked,
                ConfidenceScore: confidence,
                Source: item.Source,
                Summary: summary,
                HazardType: "Earthquake",
                SeverityLevel: severity,
                FireAlarmLevel: null,
                Magnitude: mag,
                IsRoadBlocked: roadBlocked,
                SourceTier: sourceTier,
                SourceDomain: sourceDomain,
                SourceUrl: item.Link
            );
        }

        if (hasRoadblockKeyword && !hasFloodKeyword)
        {
            string locName = matchedHotspot != default ? matchedHotspot.Name : "Reported Road Obstruction";

            return new ExtractedNewsFloodDto(
                IsFloodIncident: true,
                LocationName: locName,
                City: city,
                Barangay: barangay,
                Latitude: lat,
                Longitude: lng,
                EstimatedDepthInches: 0,
                DepthCategory: "Dry",
                PassableMotorcycle: false,
                PassableSedan: false,
                PassableSuvJeepney: false,
                ConfidenceScore: confidence,
                Source: item.Source,
                Summary: summary,
                HazardType: "Roadblock",
                SeverityLevel: "High",
                FireAlarmLevel: null,
                Magnitude: null,
                IsRoadBlocked: true,
                SourceTier: sourceTier,
                SourceDomain: sourceDomain,
                SourceUrl: item.Link
            );
        }

        // Default: Flood incident
        string locationName = matchedHotspot != default
            ? matchedHotspot.Name
            : "Metro Manila Flooded Corridor";

        int depthInches = 4;
        string depthCat = "Gutter";
        bool moto = true;
        bool sedan = true;
        bool suv = true;

        if (lower.Contains("chest") || lower.Contains("dibdib") || lower.Contains("lampas tao"))
        {
            depthInches = 48;
            depthCat = "ChestPlus";
            moto = false;
            sedan = false;
            suv = false;
        }
        else if (lower.Contains("waist") || lower.Contains("bewang") || lower.Contains("baywang") || lower.Contains("not passable to all") || lower.Contains("impassable to all"))
        {
            depthInches = 28;
            depthCat = "Waist";
            moto = false;
            sedan = false;
            suv = false;
        }
        else if (lower.Contains("knee") || lower.Contains("tuhod") || lower.Contains("binti") || lower.Contains("not passable to light"))
        {
            depthInches = 15;
            depthCat = "Knee";
            moto = false;
            sedan = false;
            suv = true;
        }
        else if (lower.Contains("tire") || lower.Contains("gulong") || lower.Contains("half-tire") || lower.Contains("kalahating gulong"))
        {
            depthInches = 10;
            depthCat = "HalfTire";
            moto = false;
            sedan = true;
            suv = true;
        }

        string floodSeverity = depthCat switch
        {
            "ChestPlus" or "Waist" => "Critical",
            "Knee" => "High",
            "HalfTire" => "Moderate",
            _ => "Low"
        };

        return new ExtractedNewsFloodDto(
            IsFloodIncident: true,
            LocationName: locationName,
            City: city,
            Barangay: barangay,
            Latitude: lat,
            Longitude: lng,
            EstimatedDepthInches: depthInches,
            DepthCategory: depthCat,
            PassableMotorcycle: moto,
            PassableSedan: sedan,
            PassableSuvJeepney: suv,
            ConfidenceScore: confidence,
            Source: item.Source,
            Summary: summary,
            HazardType: "Flood",
            SeverityLevel: floodSeverity,
            FireAlarmLevel: null,
            Magnitude: null,
            IsRoadBlocked: !suv,
            SourceTier: sourceTier,
            SourceDomain: sourceDomain,
            SourceUrl: item.Link
        );
    }

    private static (string? Alarm, string Severity) ExtractFireAlarm(string lower)
    {
        if (lower.Contains("general alarm")) return ("General Alarm", "Critical");
        if (lower.Contains("task force delta")) return ("Task Force Delta", "Critical");
        if (lower.Contains("task force charlie")) return ("Task Force Charlie", "Critical");
        if (lower.Contains("task force bravo")) return ("Task Force Bravo", "Critical");
        if (lower.Contains("task force alpha")) return ("Task Force Alpha", "Critical");
        if (lower.Contains("5th alarm") || lower.Contains("fifth alarm")) return ("5th Alarm", "Critical");
        if (lower.Contains("4th alarm") || lower.Contains("fourth alarm")) return ("4th Alarm", "Critical");
        if (lower.Contains("3rd alarm") || lower.Contains("third alarm")) return ("3rd Alarm", "High");
        if (lower.Contains("2nd alarm") || lower.Contains("second alarm")) return ("2nd Alarm", "High");
        if (lower.Contains("1st alarm") || lower.Contains("first alarm")) return ("1st Alarm", "Moderate");
        return (null, "High");
    }

    private static string? ExtractDomain(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return uri.Host.Replace("www.", "", StringComparison.OrdinalIgnoreCase).ToLowerInvariant();
        }
        return null;
    }

    private static string ClassifySourceTier(string source, string? domain)
    {
        var s = source.ToLowerInvariant();
        var d = domain?.ToLowerInvariant() ?? string.Empty;

        if (d.EndsWith(".gov.ph") || s.Contains("pagasa") || s.Contains("mmda")
            || s.Contains("phivolcs") || s.Contains("ndrrmc") || s.Contains("bfp")
            || s.Contains("mgb") || s.Contains("official") || s.Contains("dost"))
        {
            return "OfficialAgency";
        }

        return "AccreditedNews";
    }
}
