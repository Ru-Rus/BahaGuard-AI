using BahaGuard.Application.DTOs;

namespace BahaGuard.Application.Interfaces;

public interface IPhWeatherService
{
    Task<IReadOnlyList<RegionalWeatherDto>> GetPhilippineRegionalStatusAsync(
        CancellationToken cancellationToken = default);
}

public interface IHelpBoardService
{
    IReadOnlyList<HelpRequestDto> GetActiveRequests(string? category = null, string? city = null);
    HelpRequestDto CreateRequest(CreateHelpRequestDto request);
    HelpRequestDto? ResolveRequest(Guid id);
    bool DeleteRequest(Guid id);
}
