using System.ComponentModel.DataAnnotations;

namespace BahaGuard.Application.DTOs;

public record RegionalWeatherDto(
    string Region,
    string City,
    double Latitude,
    double Longitude,
    double TemperatureC,
    double PrecipitationMm,
    double WindKmh,
    string RainfallAlert,
    DateTimeOffset UpdatedAtUtc
);

public record HelpRequestDto(
    Guid Id,
    string Category,
    string Title,
    string Details,
    string City,
    string? ContactInfo,
    string Urgency,
    string Status,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset ExpiresAtUtc
);

public record CreateHelpRequestDto(
    [Required, StringLength(40)] string Category,
    [Required, StringLength(120, MinimumLength = 4)] string Title,
    [Required, StringLength(500, MinimumLength = 6)] string Details,
    [Required, StringLength(80)] string City,
    [StringLength(120)] string? ContactInfo = null,
    [StringLength(20)] string? Urgency = "Normal"
);
