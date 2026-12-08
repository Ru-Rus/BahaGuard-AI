namespace BahaGuard.Application.DTOs;

public record PassabilityDto(
    bool Motorcycle,
    bool Sedan,
    bool SuvOrJeepney
);

public record FloodAnalysisResultDto(
    bool IsValidFloodReport,
    string? RejectionReason,
    string NormalizedLocation,
    int EstimatedDepthInches,
    string DepthCategory,
    PassabilityDto Passability,
    decimal ConfidenceScore,
    string CommuterAdvisory,
    string HazardType = "Flood",
    string SeverityLevel = "Moderate",
    string? FireAlarmLevel = null,
    double? Magnitude = null,
    bool IsRoadBlocked = false
);
