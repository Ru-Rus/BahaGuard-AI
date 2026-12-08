using NetTopologySuite.Geometries;

namespace BahaGuard.Domain.Entities;

public class FloodReport
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string? ReporterAlias { get; set; }
    public string RawDescription { get; set; } = string.Empty;
    public string ExtractedLocationName { get; set; } = string.Empty;
    public string? Barangay { get; set; }
    public string City { get; set; } = "Manila";

    /// <summary>
    /// Spatial Point (SRID 4326, WGS84 GPS coordinates: X=Longitude, Y=Latitude).
    /// </summary>
    public Point Coordinates { get; set; } = null!;

    public int EstimatedDepthInches { get; set; }
    public string DepthCategory { get; set; } = "Gutter";
    public bool PassableMotorcycle { get; set; }
    public bool PassableSedan { get; set; }
    public bool PassableSuvJeepney { get; set; }
    public decimal AiConfidenceScore { get; set; }

    public string? ImageUrl { get; set; }
    public string Status { get; set; } = "Active";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset ExpiresAt { get; set; }

    /// <summary>
    /// Hazard classification (Flood, Fire, Landslide, Earthquake, Roadblock).
    /// </summary>
    public string HazardType { get; set; } = "Flood";

    /// <summary>
    /// Unified severity level across all hazards (Low, Moderate, High, Critical).
    /// </summary>
    public string SeverityLevel { get; set; } = "Moderate";

    /// <summary>
    /// Optional BFP fire alarm classification (e.g., "1st Alarm", "3rd Alarm", "Task Force Alpha").
    /// </summary>
    public string? FireAlarmLevel { get; set; }

    /// <summary>
    /// Optional PHIVOLCS earthquake magnitude (e.g., 5.4).
    /// </summary>
    public double? Magnitude { get; set; }

    /// <summary>
    /// Indicates whether a roadway is blocked by debris, landslide, fallen trees, or fire response.
    /// </summary>
    public bool IsRoadBlocked { get; set; }

    /// <summary>
    /// Trust tier of the report source (OfficialAgency, AccreditedNews, CitizenReport).
    /// </summary>
    public string SourceTier { get; set; } = "CitizenReport";

    /// <summary>
    /// Display name of the agency or news outlet (e.g., "DOST-PAGASA", "GMA Integrated News").
    /// </summary>
    public string? SourceName { get; set; }

    /// <summary>
    /// Normalized domain of the originating credible source (e.g., "pagasa.dost.gov.ph").
    /// </summary>
    public string? SourceDomain { get; set; }

    /// <summary>
    /// Direct URL to the original credible advisory or news report.
    /// </summary>
    public string? SourceUrl { get; set; }

    /// <summary>
    /// Number of distinct sources or citizen confirmations corroborating this incident.
    /// </summary>
    public int CorroborationCount { get; set; } = 1;

    /// <summary>
    /// True when corroboration velocity crosses the trending hotspot threshold.
    /// </summary>
    public bool IsTrending { get; set; }

    /// <summary>
    /// Computed trend velocity score used to rank active hotspots.
    /// </summary>
    public decimal TrendScore { get; set; }

    /// <summary>
    /// Timestamp of the most recent corroboration or confirmation.
    /// </summary>
    public DateTimeOffset? LastCorroboratedAt { get; set; }

    public static TimeSpan GetDefaultLifetime(string? hazardType)
    {
        return (hazardType?.Trim().ToLowerInvariant()) switch
        {
            "fire" => TimeSpan.FromHours(4),
            "earthquake" => TimeSpan.FromHours(12),
            "landslide" => TimeSpan.FromHours(24),
            "roadblock" => TimeSpan.FromHours(24),
            _ => TimeSpan.FromHours(3)
        };
    }

    public static string NormalizeHazardType(string? hazardType)
    {
        return (hazardType?.Trim().ToLowerInvariant()) switch
        {
            "fire" or "sunog" => "Fire",
            "landslide" or "pagguho" or "mudslide" or "rockslide" => "Landslide",
            "earthquake" or "lindol" => "Earthquake",
            "roadblock" or "fallen tree" or "fallentree" or "debris" => "Roadblock",
            _ => "Flood"
        };
    }

    public static FloodReport Create(
        string rawDescription,
        string extractedLocationName,
        double latitude,
        double longitude,
        int estimatedDepthInches,
        string depthCategory,
        bool passableMotorcycle,
        bool passableSedan,
        bool passableSuvJeepney,
        decimal aiConfidenceScore,
        string? reporterAlias = null,
        string? barangay = null,
        string city = "Manila",
        string? imageUrl = null,
        TimeSpan? lifetime = null,
        string hazardType = "Flood",
        string severityLevel = "Moderate",
        string? fireAlarmLevel = null,
        double? magnitude = null,
        bool isRoadBlocked = false,
        string sourceTier = "CitizenReport",
        string? sourceName = null,
        string? sourceDomain = null,
        string? sourceUrl = null)
    {
        var now = DateTimeOffset.UtcNow;
        var geometryFactory = NetTopologySuite.NtsGeometryServices.Instance.CreateGeometryFactory(srid: 4326);
        // In GIS/WGS84, X is Longitude and Y is Latitude
        var coordinates = geometryFactory.CreatePoint(new Coordinate(longitude, latitude));
        var normalizedHazard = NormalizeHazardType(hazardType);
        var effectiveLifetime = lifetime ?? GetDefaultLifetime(normalizedHazard);

        return new FloodReport
        {
            Id = Guid.NewGuid(),
            ReporterAlias = string.IsNullOrWhiteSpace(reporterAlias) ? null : reporterAlias.Trim(),
            RawDescription = rawDescription.Trim(),
            ExtractedLocationName = extractedLocationName.Trim(),
            Barangay = string.IsNullOrWhiteSpace(barangay) ? null : barangay.Trim(),
            City = string.IsNullOrWhiteSpace(city) ? "Manila" : city.Trim(),
            Coordinates = coordinates,
            EstimatedDepthInches = estimatedDepthInches,
            DepthCategory = depthCategory,
            PassableMotorcycle = passableMotorcycle,
            PassableSedan = passableSedan,
            PassableSuvJeepney = passableSuvJeepney,
            AiConfidenceScore = aiConfidenceScore,
            ImageUrl = imageUrl,
            Status = "Active",
            CreatedAt = now,
            ExpiresAt = now.Add(effectiveLifetime),
            HazardType = normalizedHazard,
            SeverityLevel = string.IsNullOrWhiteSpace(severityLevel) ? "Moderate" : severityLevel.Trim(),
            FireAlarmLevel = string.IsNullOrWhiteSpace(fireAlarmLevel) ? null : fireAlarmLevel.Trim(),
            Magnitude = magnitude,
            IsRoadBlocked = isRoadBlocked,
            SourceTier = string.IsNullOrWhiteSpace(sourceTier) ? "CitizenReport" : sourceTier.Trim(),
            SourceName = string.IsNullOrWhiteSpace(sourceName) ? null : sourceName.Trim(),
            SourceDomain = string.IsNullOrWhiteSpace(sourceDomain) ? null : sourceDomain.Trim(),
            SourceUrl = string.IsNullOrWhiteSpace(sourceUrl) ? null : sourceUrl.Trim(),
            CorroborationCount = 1,
            IsTrending = false,
            TrendScore = 0m,
            LastCorroboratedAt = now
        };
    }
}
