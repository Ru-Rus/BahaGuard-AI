using BahaGuard.Application.DTOs;

namespace BahaGuard.Application.Interfaces;

public interface IOfficialAdvisoryService
{
    Task<IReadOnlyList<OfficialAdvisoryDto>> GetOfficialAdvisoriesAsync(
        int limit = 10,
        CancellationToken cancellationToken = default);
}
