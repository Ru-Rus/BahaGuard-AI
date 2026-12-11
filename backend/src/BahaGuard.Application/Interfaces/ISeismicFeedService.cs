using BahaGuard.Application.DTOs;

namespace BahaGuard.Application.Interfaces;

public interface ISeismicFeedService
{
    Task<IReadOnlyList<SeismicEventDto>> GetRecentPhilippineQuakesAsync(
        int days = 7,
        double minMagnitude = 3.0,
        CancellationToken cancellationToken = default);
}
