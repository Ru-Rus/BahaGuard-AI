using System.Text.RegularExpressions;
using BahaGuard.Application.DTOs;

namespace BahaGuard.Infrastructure.AI;

/// <summary>
/// Specialized Tagalog/Taglish NLP normalization engine for Metro Manila flood reports.
/// Extracts landmarks, detects water depth indicators, evaluates vehicle passability,
/// and produces structured outputs.
/// </summary>
public static class TaglishNormalizer
{
    private static readonly (string[] Keywords, string Category, int Inches, bool Moto, bool Sedan, bool Suv, string Advisory)[] DepthRules =
    [
        (
            ["dibdib", "chest", "chest-deep", "leeg", "lampas tao", "bubong"],
            "ChestPlus",
            48,
            false,
            false,
            false,
            "Critical flood depth (chest to neck level). Impassable to all vehicles. Evacuation required."
        ),
        (
            ["bewang", "baywang", "waist", "waist-deep", "lubog", "pusod", "tiyan", "lubog na"],
            "Waist",
            28,
            false,
            false,
            false,
            "Waist-deep flood. Impassable to all vehicles including SUVs. Avoid this route."
        ),
        (
            ["tuhod", "knee", "knee-deep", "binti", "hanggang tuhod", "hanggang binti"],
            "Knee",
            15,
            false,
            false,
            true,
            "Knee-deep flood. Not passable to motorcycles and sedans. High-clearance SUVs and trucks use extreme caution."
        ),
        (
            ["gulong", "half tire", "half-tire", "kalahating gulong", "tire-deep", "tires", "tire"],
            "HalfTire",
            10,
            false,
            true,
            true,
            "Half-tire water depth. Impassable to motorcycles. Sedans drive with caution."
        ),
        (
            ["talampakan", "gutter", "gutter-deep", "babaw", "tapon", "ankle"],
            "Gutter",
            4,
            true,
            true,
            true,
            "Gutter-deep water. Passable to all vehicle types. Drive at moderate speed."
        )
    ];

    private static readonly (string[] Patterns, string Normalized)[] ManilaLandmarks =
    [
        (["ust dapitan", "dapitan ust", "dapitan"], "Dapitan St cor. Lacson Ave (UST area), Sampaloc, Manila"),
        (["ust espana", "ust españa", "españa ust", "espana ust"], "España Blvd (UST area), Sampaloc, Manila"),
        (["españa lacson", "espana lacson", "lacson españa", "lacson espana"], "España Blvd cor. Lacson Ave, Sampaloc, Manila"),
        (["ust noval", "noval ust", "p noval", "p. noval"], "P. Noval St (UST area), Sampaloc, Manila"),
        (["españa", "espana"], "España Blvd, Sampaloc, Manila"),
        (["taft pedro gil", "pedro gil taft"], "Taft Ave cor. Pedro Gil St, Malate, Manila"),
        (["taft pgh", "taft padre faura", "padre faura taft"], "Taft Ave cor. Padre Faura St (PGH area), Ermita, Manila"),
        (["taft quirino", "quirino taft"], "Taft Ave cor. Quirino Ave, Malate, Manila"),
        (["taft un", "taft u.n.", "un ave taft"], "Taft Ave cor. United Nations Ave, Ermita, Manila"),
        (["taft"], "Taft Ave, Manila"),
        (["edsa shaw", "shaw edsa", "shaw crossing"], "EDSA cor. Shaw Blvd, Mandaluyong"),
        (["edsa ortigas", "ortigas edsa"], "EDSA cor. Ortigas Ave, Quezon City"),
        (["edsa taft", "pasay rotonda"], "EDSA cor. Taft Ave (Pasay Rotonda), Pasay"),
        (["edsa cubao", "cubao edsa"], "EDSA cor. Aurora Blvd (Cubao), Quezon City"),
        (["edsa"], "EDSA, Metro Manila"),
        (["quiapo", "quezon blvd", "underpass quiapo"], "Quezon Blvd (Quiapo Church area), Manila"),
        (["morayta", "nicanor reyes"], "Nicanor Reyes St (Morayta), Sampaloc, Manila"),
        (["rizal ave", "avenida", "doroteo jose"], "Rizal Ave (Avenida), Santa Cruz, Manila"),
        (["maysilo circle", "boni maysilo"], "Maysilo Circle, Boni Ave, Mandaluyong"),
        (["araneta ave", "g. araneta", "talayan"], "G. Araneta Ave cor. E. Rodriguez Sr. Ave, Quezon City"),
        (["buendia", "gil puyat"], "Gil Puyat Ave (Buendia), Makati/Pasay"),
        (["roces ave", "don a. roces"], "Don A. Roces Ave, Quezon City"),
        (["katipunan", "ateneo"], "Katipunan Ave, Quezon City"),
        (["kennon road", "kennon", "baguio"], "Kennon Road / Baguio City, Benguet"),
        (["marcos highway", "marilaque"], "Marcos Highway / Marilaque Corridor, Rizal"),
        (["antipolo", "sumulong"], "Sumulong Highway, Antipolo, Rizal"),
        (["bacoor", "aguinaldo highway", "cavite"], "Aguinaldo Highway, Bacoor, Cavite"),
        (["marilao", "meycauayan", "malolos", "bulacan"], "MacArthur Highway, Bulacan"),
        (["cebu city", "colon st", "mandaue", "cebu"], "Cebu City / Metro Cebu"),
        (["davao city", "davao"], "Davao City, Davao del Sur"),
        (["legazpi", "albay", "mayon"], "Legazpi City, Albay"),
        (["iloilo"], "Iloilo City, Iloilo"),
        (["cagayan de oro", "cdo"], "Cagayan de Oro City, Misamis Oriental"),
        (["batangas"], "Batangas City, Batangas"),
        (["san fernando", "angeles", "pampanga"], "San Fernando, Pampanga"),
        (["tondo", "divisoria"], "Tondo / Divisoria, Manila")
    ];

    private static readonly (string[] Keywords, string AlarmLabel, string Severity)[] FireAlarmRules =
    [
        (["general alarm"], "General Alarm", "Critical"),
        (["task force delta"], "Task Force Delta", "Critical"),
        (["task force charlie"], "Task Force Charlie", "Critical"),
        (["task force bravo"], "Task Force Bravo", "Critical"),
        (["task force alpha"], "Task Force Alpha", "Critical"),
        (["5th alarm", "fifth alarm"], "5th Alarm", "Critical"),
        (["4th alarm", "fourth alarm"], "4th Alarm", "Critical"),
        (["3rd alarm", "third alarm"], "3rd Alarm", "High"),
        (["2nd alarm", "second alarm"], "2nd Alarm", "High"),
        (["1st alarm", "first alarm"], "1st Alarm", "Moderate")
    ];

    private static readonly Regex MagnitudeRegex = new(
        @"(?:magnitude|mag\.?|m)\s*[:=]?\s*(\d(?:\.\d{1,2})?)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly HashSet<string> SpamKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "spam", "not flood", "not a flood", "sunny day", "fake report", "bogus", "meme", "test fake", "fire drill"
    };

    public static FloodAnalysisResultDto Normalize(string rawDescription, bool hasImage = false)
    {
        var trimmed = rawDescription?.Trim() ?? string.Empty;
        var lower = trimmed.ToLowerInvariant();

        // 1. Spam check
        foreach (var spam in SpamKeywords)
        {
            if (lower.Contains(spam))
            {
                return new FloodAnalysisResultDto(
                    IsValidFloodReport: false,
                    RejectionReason: "Content flagged as non-hazard, drill, sunny weather, or invalid report.",
                    NormalizedLocation: "Unknown",
                    EstimatedDepthInches: 0,
                    DepthCategory: "Dry",
                    Passability: new PassabilityDto(true, true, true),
                    ConfidenceScore: 0.96m,
                    CommuterAdvisory: "Incident rejected: does not report an active hazard.",
                    HazardType: "Flood",
                    SeverityLevel: "Low"
                );
            }
        }

        // 2. Normalized landmark extraction
        string normalizedLocation = ExtractNormalizedLocation(trimmed, lower);

        // 3. Confidence Score (multimodal image gives higher confidence)
        decimal confidence = hasImage ? 0.94m : 0.88m;

        // 4. Multi-hazard detection (Fire, Landslide, Earthquake, Roadblock, default Flood)
        bool isRoadBlocked = lower.Contains("sarado") || lower.Contains("impassable")
            || lower.Contains("not passable") || lower.Contains("hindi madaanan")
            || lower.Contains("di madaanan") || lower.Contains("blocked")
            || lower.Contains("road closed") || lower.Contains("barado");

        if (IsFireReport(lower))
        {
            string? alarmLevel = null;
            string severity = "Moderate";
            foreach (var rule in FireAlarmRules)
            {
                if (rule.Keywords.Any(k => lower.Contains(k)))
                {
                    alarmLevel = rule.AlarmLabel;
                    severity = rule.Severity;
                    break;
                }
            }

            if (alarmLevel == null && (lower.Contains("malaking sunog") || lower.Contains("massive fire") || lower.Contains("residential fire")))
            {
                severity = "High";
            }

            bool severeFire = severity is "High" or "Critical";
            bool roadBlocked = isRoadBlocked || severeFire;

            return new FloodAnalysisResultDto(
                IsValidFloodReport: true,
                RejectionReason: null,
                NormalizedLocation: normalizedLocation,
                EstimatedDepthInches: 0,
                DepthCategory: "Dry",
                Passability: new PassabilityDto(!roadBlocked, !roadBlocked, !roadBlocked),
                ConfidenceScore: confidence,
                CommuterAdvisory: alarmLevel != null
                    ? $"Active fire ({alarmLevel}) reported. Keep roads clear for BFP fire trucks and avoid the area."
                    : "Active fire (sunog) reported. Yield to emergency responders and avoid nearby streets.",
                HazardType: "Fire",
                SeverityLevel: severity,
                FireAlarmLevel: alarmLevel,
                Magnitude: null,
                IsRoadBlocked: roadBlocked
            );
        }

        if (IsLandslideReport(lower))
        {
            bool severeSlide = isRoadBlocked || lower.Contains("major") || lower.Contains("malaking pagguho")
                || lower.Contains("buried") || lower.Contains("natabunan");
            string severity = severeSlide ? "Critical" : "High";

            return new FloodAnalysisResultDto(
                IsValidFloodReport: true,
                RejectionReason: null,
                NormalizedLocation: normalizedLocation,
                EstimatedDepthInches: 0,
                DepthCategory: "Dry",
                Passability: new PassabilityDto(false, false, false),
                ConfidenceScore: confidence,
                CommuterAdvisory: "Landslide / slope collapse reported. Roadway may be impassable and unstable—reroute immediately.",
                HazardType: "Landslide",
                SeverityLevel: severity,
                FireAlarmLevel: null,
                Magnitude: null,
                IsRoadBlocked: true
            );
        }

        if (IsEarthquakeReport(lower))
        {
            double? magnitude = ExtractMagnitude(trimmed);
            string severity = magnitude switch
            {
                >= 6.0 => "Critical",
                >= 5.0 => "High",
                >= 4.0 => "Moderate",
                _ => lower.Contains("malakas") || lower.Contains("strong") ? "High" : "Moderate"
            };

            return new FloodAnalysisResultDto(
                IsValidFloodReport: true,
                RejectionReason: null,
                NormalizedLocation: normalizedLocation,
                EstimatedDepthInches: 0,
                DepthCategory: "Dry",
                Passability: new PassabilityDto(!isRoadBlocked, !isRoadBlocked, !isRoadBlocked),
                ConfidenceScore: confidence,
                CommuterAdvisory: magnitude.HasValue
                    ? $"Magnitude {magnitude.Value:F1} earthquake reported. Watch for aftershocks, falling debris, and damaged bridges."
                    : "Earthquake (lindol) felt in the area. Stay alert for aftershocks and inspect structures/bridges.",
                HazardType: "Earthquake",
                SeverityLevel: severity,
                FireAlarmLevel: null,
                Magnitude: magnitude,
                IsRoadBlocked: isRoadBlocked
            );
        }

        if (IsRoadblockReport(lower) && !HasExplicitFloodKeyword(lower))
        {
            string severity = isRoadBlocked || lower.Contains("collapsed") ? "High" : "Moderate";

            return new FloodAnalysisResultDto(
                IsValidFloodReport: true,
                RejectionReason: null,
                NormalizedLocation: normalizedLocation,
                EstimatedDepthInches: 0,
                DepthCategory: "Dry",
                Passability: new PassabilityDto(!isRoadBlocked, false, false),
                ConfidenceScore: confidence,
                CommuterAdvisory: "Road obstruction / fallen tree reported. Expect lane closures and seek alternate routes.",
                HazardType: "Roadblock",
                SeverityLevel: severity,
                FireAlarmLevel: null,
                Magnitude: null,
                IsRoadBlocked: true
            );
        }

        // 5. Default Flood: Depth and passability evaluation
        int depthInches = 6;
        string depthCategory = "HalfTire";
        bool passableMoto = false;
        bool passableSedan = true;
        bool passableSuv = true;
        string advisory = "Flood detected. Passable to sedans and SUVs with caution.";

        foreach (var rule in DepthRules)
        {
            if (rule.Keywords.Any(k => lower.Contains(k)))
            {
                depthCategory = rule.Category;
                depthInches = rule.Inches;
                passableMoto = rule.Moto;
                passableSedan = rule.Sedan;
                passableSuv = rule.Suv;
                advisory = rule.Advisory;
                break;
            }
        }

        string floodSeverity = depthCategory switch
        {
            "ChestPlus" or "Waist" => "Critical",
            "Knee" => "High",
            "HalfTire" => "Moderate",
            _ => "Low"
        };

        return new FloodAnalysisResultDto(
            IsValidFloodReport: true,
            RejectionReason: null,
            NormalizedLocation: normalizedLocation,
            EstimatedDepthInches: depthInches,
            DepthCategory: depthCategory,
            Passability: new PassabilityDto(passableMoto, passableSedan, passableSuv),
            ConfidenceScore: confidence,
            CommuterAdvisory: advisory,
            HazardType: "Flood",
            SeverityLevel: floodSeverity,
            FireAlarmLevel: null,
            Magnitude: null,
            IsRoadBlocked: !passableSuv || isRoadBlocked
        );
    }

    public static double? ExtractMagnitude(string text)
    {
        var match = MagnitudeRegex.Match(text);
        if (match.Success && double.TryParse(match.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var mag))
        {
            if (mag is >= 1.0 and <= 10.0)
            {
                return Math.Round(mag, 1);
            }
        }
        return null;
    }

    private static string ExtractNormalizedLocation(string trimmed, string lower)
    {
        foreach (var landmark in ManilaLandmarks)
        {
            if (landmark.Patterns.Any(p => lower.Contains(p)))
            {
                return landmark.Normalized;
            }
        }

        var cleanText = Regex.Replace(trimmed, @"[^\w\s\.,\-]", "").Trim();
        if (string.IsNullOrEmpty(cleanText))
        {
            return "Reported Incident Area";
        }

        return char.ToUpperInvariant(cleanText[0]) + cleanText[1..Math.Min(cleanText.Length, 60)];
    }

    private static bool IsFireReport(string lower) =>
        lower.Contains("sunog") || lower.Contains("nasusunog") || lower.Contains("fire alarm")
        || lower.Contains("1st alarm") || lower.Contains("2nd alarm") || lower.Contains("3rd alarm")
        || lower.Contains("4th alarm") || lower.Contains("5th alarm") || lower.Contains("general alarm")
        || lower.Contains("task force alpha") || lower.Contains("task force bravo")
        || lower.Contains("task force charlie") || lower.Contains("task force delta")
        || lower.Contains("bfp") || lower.Contains("residential fire") || lower.Contains("warehouse fire")
        || Regex.IsMatch(lower, @"\bfire\b");

    private static bool IsLandslideReport(string lower) =>
        lower.Contains("landslide") || lower.Contains("pagguho") || lower.Contains("gumuho")
        || lower.Contains("mudslide") || lower.Contains("rockslide") || lower.Contains("soil erosion");

    private static bool IsEarthquakeReport(string lower) =>
        lower.Contains("lindol") || lower.Contains("lumindol") || lower.Contains("earthquake")
        || lower.Contains("phivolcs") || lower.Contains("aftershock") || lower.Contains("magnitude");

    private static bool IsRoadblockReport(string lower) =>
        lower.Contains("natumbang puno") || lower.Contains("fallen tree") || lower.Contains("roadblock")
        || lower.Contains("road closure") || lower.Contains("collapsed bridge") || lower.Contains("bumagsak na poste")
        || lower.Contains("debris");

    private static bool HasExplicitFloodKeyword(string lower) =>
        lower.Contains("baha") || lower.Contains("flood") || lower.Contains("tubig")
        || lower.Contains("tuhod") || lower.Contains("bewang") || lower.Contains("gutter")
        || lower.Contains("gulong") || lower.Contains("lubog");
}
