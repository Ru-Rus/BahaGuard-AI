using BahaGuard.Application.DTOs;

namespace BahaGuard.Application.Interfaces;

public interface IFloodReportService
{
    Task<FloodReportResponseDto> CreateReportAsync(
        CreateFloodReportDto dto,
        Stream? imageStream = null,
        string? mimeType = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<FloodReportResponseDto>> GetNearbyReportsAsync(
        NearbyReportsQuery query,
        CancellationToken cancellationToken = default);

    Task<FloodReportResponseDto?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<ConfirmReportResponseDto> ConfirmReportAsync(
        Guid id,
        ConfirmReportRequestDto request,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<FloodReportResponseDto>> GetTrendingHotspotsAsync(
        int limit = 10,
        string? hazardType = null,
        string? city = null,
        CancellationToken cancellationToken = default);

    Task<IncidentSummaryDto> GetIncidentSummaryAsync(
        CancellationToken cancellationToken = default);

    Task<RouteCheckResponseDto> CheckRouteHazardsAsync(
        RouteCheckRequestDto request,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<FloodReportResponseDto>> GetActiveReportsAsync(
        int limit = 100,
        CancellationToken cancellationToken = default);

    Task<ConfirmReportResponseDto> DismissReportAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<IncidentAnalyticsDto> GetIncidentAnalyticsAsync(
        int days = 7,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<FloodReportResponseDto>> GetExportableActiveReportsAsync(
        string? hazardType = null,
        CancellationToken cancellationToken = default);
}
