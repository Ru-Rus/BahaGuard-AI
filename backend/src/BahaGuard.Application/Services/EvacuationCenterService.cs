using BahaGuard.Application.DTOs;
using BahaGuard.Application.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace BahaGuard.Application.Services;

public class EvacuationCenterService(IBahaGuardDbContext dbContext) : IEvacuationCenterService
{
    private const double HazardSafetyRadiusMeters = 400.0;

    private sealed record ShelterSeed(
        string Id,
        string Name,
        string City,
        string Region,
        string Type,
        double Latitude,
        double Longitude,
        int Capacity,
        string ContactNumber);

    private static readonly IReadOnlyList<ShelterSeed> Shelters =
    [
        // Metro Manila (NCR)
        new("ncr-marikina-sports", "Marikina Sports Center", "Marikina City", "NCR", "LGU Evacuation Complex", 14.6345, 121.0977, 5000, "(02) 8646-2436"),
        new("ncr-rizal-memorial", "Rizal Memorial Sports Complex", "Manila", "NCR", "National Shelter", 14.5633, 120.9922, 4000, "(02) 8527-5174"),
        new("ncr-qmc-covered", "Quezon Memorial Circle Covered Court", "Quezon City", "NCR", "LGU Evacuation Center", 14.6514, 121.0493, 3500, "122"),
        new("ncr-pasig-rainforest", "Pasig Rainforest Evacuation Hub", "Pasig City", "NCR", "LGU Evacuation Center", 14.5736, 121.0998, 2500, "(02) 8643-0000"),
        new("ncr-makati-coliseum", "Makati Coliseum", "Makati City", "NCR", "LGU Evacuation Center", 14.5718, 121.0216, 2000, "168"),
        new("ncr-taguig-lakeshore", "Taguig Lakeshore Hall", "Taguig City", "NCR", "LGU Evacuation Center", 14.5133, 121.0637, 2200, "(02) 8789-3200"),
        new("ncr-valenzuela-astro", "Valenzuela Astrodome", "Valenzuela City", "NCR", "LGU Evacuation Center", 14.6941, 120.9606, 3000, "(02) 8352-5000"),
        new("ncr-caloocan-sports", "Caloocan Sports Complex", "Caloocan City", "NCR", "LGU Evacuation Center", 14.7495, 121.0434, 2800, "(02) 8288-8811"),
        new("ncr-paranaque-sports", "Parañaque City Sports Complex", "Parañaque City", "NCR", "LGU Evacuation Center", 14.4793, 121.0198, 2000, "(02) 8820-7783"),
        new("ncr-laspinas-evac", "Las Piñas City Evacuation Center", "Las Piñas City", "NCR", "LGU Evacuation Center", 14.4445, 120.9939, 1800, "(02) 8874-5050"),
        new("ncr-san-juan-arena", "FilOil EcoOil Centre (San Juan Arena)", "San Juan City", "NCR", "LGU Evacuation Complex", 14.6042, 121.0339, 2500, "(02) 8724-2548"),

        // Luzon (Outside NCR)
        new("car-baguio-conv", "Baguio Convention & Cultural Center", "Baguio City", "CAR", "Regional Evacuation Center", 16.4040, 120.6001, 2500, "(074) 442-1900"),
        new("r3-malolos-sports", "Malolos Sports & Convention Center", "Malolos, Bulacan", "Region III", "Provincial Evacuation Hub", 14.8433, 120.8114, 3000, "(044) 791-0566"),
        new("r4a-antipolo-ynnares", "Ynares Center Antipolo", "Antipolo, Rizal", "Region IV-A", "Provincial Evacuation Hub", 14.5880, 121.1745, 4500, "(02) 8689-4500"),
        new("r4a-cavite-bacoor", "Bacoor Strike Gymnasium", "Bacoor, Cavite", "Region IV-A", "LGU Evacuation Center", 14.4494, 120.9589, 2500, "(046) 481-4100"),
        new("r5-albay-astrodome", "Albay Astrodome", "Legazpi City, Albay", "Region V", "Regional Disaster Shelter", 13.1391, 123.7438, 4000, "(052) 742-1191"),
        new("r5-naga-coliseum", "Jesse M. Robredo Coliseum", "Naga City, Camarines Sur", "Region V", "Regional Disaster Shelter", 13.6218, 123.1948, 5000, "(054) 473-2328"),

        // Visayas
        new("r7-cebu-sports", "Cebu City Sports Center", "Cebu City", "Region VII", "Regional Evacuation Complex", 10.3016, 123.8950, 6000, "(032) 262-1424"),
        new("r7-mandaue-sports", "Mandaue City Cultural & Sports Complex", "Mandaue City", "Region VII", "LGU Evacuation Center", 10.3236, 123.9412, 3000, "(032) 344-4747"),
        new("r6-iloilo-sports", "Iloilo Sports Complex", "Iloilo City", "Region VI", "Regional Evacuation Complex", 10.7131, 122.5621, 4500, "(033) 333-3333"),
        new("r8-tacloban-astro", "Tacloban City Convention Center (Astrodome)", "Tacloban City", "Region VIII", "Regional Disaster Shelter", 11.2361, 125.0047, 5000, "(053) 888-0911"),

        // Mindanao
        new("r11-davao-almendras", "Davao City Recreation Center (Almendras Gym)", "Davao City", "Region XI", "LGU Evacuation Center", 7.0684, 125.6111, 3500, "911"),
        new("r10-cdo-tourism", "Cagayan de Oro City Evacuation Center", "Cagayan de Oro", "Region X", "LGU Evacuation Center", 8.4772, 124.6459, 3000, "(088) 857-3988"),
        new("r9-zamboanga-coliseum", "Joaquin F. Enriquez Memorial Sports Complex", "Zamboanga City", "Region IX", "Regional Evacuation Complex", 6.9135, 122.0672, 4000, "(062) 991-2267")
    ];

    public async Task<IReadOnlyList<EvacuationCenterDto>> GetNearbyCentersAsync(
        double latitude,
        double longitude,
        double radiusMeters = 25000.0,
        bool onlyHazardFree = false,
        CancellationToken cancellationToken = default)
    {
        var effectiveRadius = Math.Clamp(radiusMeters, 1000.0, 200000.0);
        var now = DateTimeOffset.UtcNow;

        var activeHazards = await dbContext.FloodReports
            .AsNoTracking()
            .Where(r => r.Status == "Active" && r.ExpiresAt > now)
            .Select(r => new { Lat = r.Coordinates.Y, Lng = r.Coordinates.X })
            .ToListAsync(cancellationToken);

        var results = new List<EvacuationCenterDto>();

        foreach (var shelter in Shelters)
        {
            var distance = CalculateHaversineMeters(latitude, longitude, shelter.Latitude, shelter.Longitude);
            if (distance > effectiveRadius)
            {
                continue;
            }

            var nearbyHazards = activeHazards.Count(h =>
                CalculateHaversineMeters(shelter.Latitude, shelter.Longitude, h.Lat, h.Lng) <= HazardSafetyRadiusMeters);

            var isHazardFree = nearbyHazards == 0;
            if (onlyHazardFree && !isHazardFree)
            {
                continue;
            }

            results.Add(new EvacuationCenterDto(
                Id: shelter.Id,
                Name: shelter.Name,
                City: shelter.City,
                Region: shelter.Region,
                Type: shelter.Type,
                Latitude: shelter.Latitude,
                Longitude: shelter.Longitude,
                Capacity: shelter.Capacity,
                ContactNumber: shelter.ContactNumber,
                DistanceMeters: Math.Round(distance, 1),
                IsHazardFree: isHazardFree,
                NearbyHazardCount: nearbyHazards));
        }

        return results
            .OrderByDescending(c => c.IsHazardFree)
            .ThenBy(c => c.DistanceMeters)
            .ToList();
    }

    public async Task<EvacuationCenterDto?> GetNearestSafeCenterAsync(
        double latitude,
        double longitude,
        CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        var activeHazards = await dbContext.FloodReports
            .AsNoTracking()
            .Where(r => r.Status == "Active" && r.ExpiresAt > now)
            .Select(r => new { Lat = r.Coordinates.Y, Lng = r.Coordinates.X })
            .ToListAsync(cancellationToken);

        EvacuationCenterDto? bestSafe = null;
        EvacuationCenterDto? bestFallback = null;

        foreach (var shelter in Shelters)
        {
            var distance = CalculateHaversineMeters(latitude, longitude, shelter.Latitude, shelter.Longitude);
            var nearbyHazards = activeHazards.Count(h =>
                CalculateHaversineMeters(shelter.Latitude, shelter.Longitude, h.Lat, h.Lng) <= HazardSafetyRadiusMeters);

            var dto = new EvacuationCenterDto(
                Id: shelter.Id,
                Name: shelter.Name,
                City: shelter.City,
                Region: shelter.Region,
                Type: shelter.Type,
                Latitude: shelter.Latitude,
                Longitude: shelter.Longitude,
                Capacity: shelter.Capacity,
                ContactNumber: shelter.ContactNumber,
                DistanceMeters: Math.Round(distance, 1),
                IsHazardFree: nearbyHazards == 0,
                NearbyHazardCount: nearbyHazards);

            if (dto.IsHazardFree && (bestSafe == null || dto.DistanceMeters < bestSafe.DistanceMeters))
            {
                bestSafe = dto;
            }

            if (bestFallback == null || dto.DistanceMeters < bestFallback.DistanceMeters)
            {
                bestFallback = dto;
            }
        }

        return bestSafe ?? bestFallback;
    }

    private static double CalculateHaversineMeters(double lat1, double lon1, double lat2, double lon2)
    {
        const double earthRadius = 6371000.0;
        var dLat = (lat2 - lat1) * Math.PI / 180.0;
        var dLon = (lon2 - lon1) * Math.PI / 180.0;
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(lat1 * Math.PI / 180.0) * Math.Cos(lat2 * Math.PI / 180.0) *
                Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        return earthRadius * c;
    }
}
