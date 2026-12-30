namespace BahaGuard.Application.DTOs;

public record SeismicEventDto(
    string Id,
    string Title,
    string Place,
    double Magnitude,
    double DepthKm,
    double Latitude,
    double Longitude,
    DateTimeOffset OccurredAtUtc,
    string Source,
    string? SourceUrl,
    string AlertLevel
);
