namespace BahaGuard.Application.DTOs;

public record OfficialAdvisoryDto(
    string Id,
    string Agency,
    string Category,
    string Severity,
    string Title,
    string Summary,
    DateTimeOffset PublishedAtUtc,
    string? SourceUrl,
    Guid? LinkedIncidentId = null,
    double? Latitude = null,
    double? Longitude = null
);
