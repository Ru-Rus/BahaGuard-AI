using System.ComponentModel.DataAnnotations;

namespace BahaGuard.Application.DTOs;

public record IncidentSummaryDto(
    int TotalActive,
    int TrendingCount,
    int CriticalCount,
    Dictionary<string, int> ByHazardType,
    Dictionary<string, int> BySourceTier,
    DateTimeOffset GeneratedAtUtc
);

public record RouteCheckRequestDto(
    [Range(-90.0, 90.0)] double StartLatitude,
    [Range(-180.0, 180.0)] double StartLongitude,
    [Range(-90.0, 90.0)] double EndLatitude,
    [Range(-180.0, 180.0)] double EndLongitude,
    string? VehicleType = "Sedan",
    [Range(100.0, 5000.0)] double BufferMeters = 500.0,
    IReadOnlyList<RouteCoordinateDto>? Waypoints = null
);

public record RouteHazardMatchDto(
    FloodReportResponseDto Report,
    double DistanceToRouteMeters,
    bool IsBlocking,
    string Reason
);

public record RouteCheckResponseDto(
    bool IsSafe,
    string RiskLevel,
    string Summary,
    double RouteDistanceKm,
    double BufferMeters,
    int TotalHazardsOnRoute,
    int BlockingHazardsCount,
    IReadOnlyList<RouteHazardMatchDto> Hazards
);
