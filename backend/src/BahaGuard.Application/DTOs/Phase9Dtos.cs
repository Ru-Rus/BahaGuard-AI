namespace BahaGuard.Application.DTOs;

public record RouteCoordinateDto(
    double Latitude,
    double Longitude
);

public record EvacuationCenterDto(
    string Id,
    string Name,
    string City,
    string Region,
    string Type,
    double Latitude,
    double Longitude,
    int Capacity,
    string ContactNumber,
    double DistanceMeters,
    bool IsHazardFree,
    int NearbyHazardCount
);
