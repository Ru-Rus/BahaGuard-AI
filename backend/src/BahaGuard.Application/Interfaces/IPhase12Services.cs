using BahaGuard.Application.DTOs;

namespace BahaGuard.Application.Interfaces;

public interface IPhWeatherService
{
    Task<IReadOnlyList<RegionalWeatherDto>> GetPhilippineRegionalStatusAsync(
        CancellationToken cancellationToken = default);
}

public interface IHelpBoardService
{
    Task<IReadOnlyList<HelpRequestDto>> GetActiveRequestsAsync(
        string? category = null,
        string? city = null,
        CancellationToken cancellationToken = default);

    Task<HelpRequestDto> CreateRequestAsync(
        CreateHelpRequestDto request,
        CancellationToken cancellationToken = default);

    Task<HelpRequestDto?> ResolveRequestAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<bool> DeleteRequestAsync(
        Guid id,
        CancellationToken cancellationToken = default);
}
