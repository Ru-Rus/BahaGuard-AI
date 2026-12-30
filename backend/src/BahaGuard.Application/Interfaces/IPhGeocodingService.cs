namespace BahaGuard.Application.Interfaces;

/// <summary>
/// Represents a resolved Philippine geographic location (city, barangay, highway, or landmark).
/// </summary>
public record GeocodingResultDto(
    string DisplayName,
    string City,
    string? Province,
    double Latitude,
    double Longitude,
    string Source
);

/// <summary>
/// Nationwide Philippine geocoding and location search service backed by a fast local gazetteer
/// and cached OpenStreetMap Nominatim lookups scoped to the Philippines (countrycodes=ph).
/// </summary>
public interface IPhGeocodingService
{
    Task<GeocodingResultDto?> ResolveAsync(string query, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<GeocodingResultDto>> SearchAsync(string query, int limit = 5, CancellationToken cancellationToken = default);
}
