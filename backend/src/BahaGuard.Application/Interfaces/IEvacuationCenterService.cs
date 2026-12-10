using BahaGuard.Application.DTOs;

namespace BahaGuard.Application.Interfaces;

public interface IEvacuationCenterService
{
    Task<IReadOnlyList<EvacuationCenterDto>> GetNearbyCentersAsync(
        double latitude,
        double longitude,
        double radiusMeters = 25000.0,
        bool onlyHazardFree = false,
        CancellationToken cancellationToken = default);

    Task<EvacuationCenterDto?> GetNearestSafeCenterAsync(
        double latitude,
        double longitude,
        CancellationToken cancellationToken = default);
}
