using BahaGuard.Application.DTOs;

namespace BahaGuard.Application.Interfaces;

public interface IAlertWebhookService
{
    Task NotifyIncidentAsync(
        FloodReportResponseDto report,
        string triggerReason,
        CancellationToken cancellationToken = default);
}
