namespace BahaGuard.Application.DTOs;

public record DailyIncidentBucketDto(
    string Date,
    int Total,
    int Flood,
    int Fire,
    int Landslide,
    int Earthquake,
    int Roadblock
);

public record CityIncidentCountDto(
    string City,
    int Count,
    int CriticalCount
);

public record IncidentAnalyticsDto(
    int WindowDays,
    int TotalIncidents,
    int ActiveIncidents,
    double VerifiedPercentage,
    Dictionary<string, int> ByHazardType,
    Dictionary<string, int> BySourceTier,
    IReadOnlyList<CityIncidentCountDto> TopCities,
    IReadOnlyList<DailyIncidentBucketDto> DailyTrend,
    DateTimeOffset GeneratedAtUtc
);
