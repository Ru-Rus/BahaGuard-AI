using BahaGuard.Application.DTOs;
using BahaGuard.Application.Interfaces;
using BahaGuard.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NetTopologySuite;
using NetTopologySuite.Geometries;

namespace BahaGuard.Application.Services;

public class FloodReportService(
    IBahaGuardDbContext dbContext,
    IGeminiVisionService geminiVisionService,
    ILogger<FloodReportService> logger) : IFloodReportService
{
    private static readonly GeometryFactory Srid4326GeometryFactory = 
        NtsGeometryServices.Instance.CreateGeometryFactory(srid: 4326);

    public async Task<FloodReportResponseDto> CreateReportAsync(
        CreateFloodReportDto dto,
        Stream? imageStream = null,
        string? mimeType = null,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Processing incident report submission at ({Lat}, {Lng})", dto.Latitude, dto.Longitude);

        // 1. Analyze incident with Gemini (Mock in Phase 1, real multimodal in Phase 2)
        var analysis = await geminiVisionService.AnalyzeIncidentAsync(
            dto.RawDescription,
            imageStream,
            mimeType,
            cancellationToken);

        if (!analysis.IsValidFloodReport)
        {
            throw new ArgumentException(
                analysis.RejectionReason ?? "Incident was rejected as non-hazard or spam content.");
        }

        // Resolve effective hazard type & hazard-specific fields (explicit user selection overrides fallback if provided)
        var effectiveHazardType = !string.IsNullOrWhiteSpace(dto.HazardType)
            ? FloodReport.NormalizeHazardType(dto.HazardType)
            : FloodReport.NormalizeHazardType(analysis.HazardType);
        var effectiveFireAlarmLevel = !string.IsNullOrWhiteSpace(dto.FireAlarmLevel)
            ? dto.FireAlarmLevel.Trim()
            : analysis.FireAlarmLevel;
        var effectiveRoadBlocked = dto.IsRoadBlocked ?? analysis.IsRoadBlocked;
        var effectiveLifetime = FloodReport.GetDefaultLifetime(effectiveHazardType);

        // 2. Create Domain Entity
        var report = FloodReport.Create(
            rawDescription: dto.RawDescription,
            extractedLocationName: analysis.NormalizedLocation,
            latitude: dto.Latitude,
            longitude: dto.Longitude,
            estimatedDepthInches: analysis.EstimatedDepthInches,
            depthCategory: analysis.DepthCategory,
            passableMotorcycle: analysis.Passability.Motorcycle,
            passableSedan: analysis.Passability.Sedan,
            passableSuvJeepney: analysis.Passability.SuvOrJeepney,
            aiConfidenceScore: analysis.ConfidenceScore,
            reporterAlias: dto.ReporterAlias,
            barangay: dto.Barangay,
            city: dto.City,
            imageUrl: dto.ImageUrl,
            lifetime: effectiveLifetime,
            hazardType: effectiveHazardType,
            severityLevel: analysis.SeverityLevel,
            fireAlarmLevel: effectiveFireAlarmLevel,
            magnitude: analysis.Magnitude,
            isRoadBlocked: effectiveRoadBlocked,
            sourceTier: "CitizenReport",
            sourceName: string.IsNullOrWhiteSpace(dto.ReporterAlias) ? "Citizen Report" : dto.ReporterAlias.Trim()
        );

        TrendingScoreCalculator.Apply(report);

        dbContext.FloodReports.Add(report);
        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Incident report {ReportId} ({HazardType}/{Severity}) successfully created for location '{Location}'",
            report.Id, report.HazardType, report.SeverityLevel, report.ExtractedLocationName);

        return MapToDto(report, distanceMeters: 0);
    }

    public async Task<IReadOnlyList<FloodReportResponseDto>> GetNearbyReportsAsync(
        NearbyReportsQuery query,
        CancellationToken cancellationToken = default)
    {
        // NetTopologySuite: X is Longitude, Y is Latitude
        var commuterPoint = Srid4326GeometryFactory.CreatePoint(new Coordinate(query.Longitude, query.Latitude));
        var now = DateTimeOffset.UtcNow;

        var baseQuery = dbContext.FloodReports
            .AsNoTracking()
            .Where(r => r.Status == "Active" && r.ExpiresAt > now)
            .Where(r => r.Coordinates.Distance(commuterPoint) <= query.RadiusMeters);

        // Optional hazard type filter
        if (!string.IsNullOrWhiteSpace(query.HazardType) &&
            !query.HazardType.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            var normalizedHazard = FloodReport.NormalizeHazardType(query.HazardType);
            baseQuery = baseQuery.Where(r => r.HazardType == normalizedHazard);
        }

        // Optional source trust tier filter
        if (!string.IsNullOrWhiteSpace(query.SourceTier) &&
            !query.SourceTier.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            var normalizedTier = query.SourceTier.Trim();
            baseQuery = baseQuery.Where(r => r.SourceTier == normalizedTier);
        }

        // Optional vehicle filter
        if (!string.IsNullOrWhiteSpace(query.VehicleType))
        {
            var normalizedVehicle = query.VehicleType.Trim().ToLowerInvariant();
            baseQuery = normalizedVehicle switch
            {
                "moto" or "motorcycle" => baseQuery.Where(r => r.PassableMotorcycle),
                "sedan" => baseQuery.Where(r => r.PassableSedan),
                "suv" or "jeepney" => baseQuery.Where(r => r.PassableSuvJeepney),
                _ => baseQuery
            };
        }

        // Query spatial distance using STDistance and order by distance
        var rawResults = await baseQuery
            .OrderBy(r => r.Coordinates.Distance(commuterPoint))
            .Select(r => new
            {
                Report = r,
                DistanceMeters = r.Coordinates.Distance(commuterPoint)
            })
            .ToListAsync(cancellationToken);

        return rawResults
            .Select(x => MapToDto(x.Report, Math.Round(x.DistanceMeters, 1)))
            .ToList();
    }

    public async Task<FloodReportResponseDto?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var report = await dbContext.FloodReports
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

        return report == null ? null : MapToDto(report, distanceMeters: null);
    }

    public async Task<ConfirmReportResponseDto> ConfirmReportAsync(
        Guid id,
        ConfirmReportRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var report = await dbContext.FloodReports
            .FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

        if (report == null)
        {
            throw new KeyNotFoundException($"Flood report with ID '{id}' was not found.");
        }

        string message;
        var now = DateTimeOffset.UtcNow;

        if (request.StillFlooded)
        {
            // Extend validity by 1 hour (capped at max 2x default lifetime from original creation)
            var maxHours = Math.Max(6, FloodReport.GetDefaultLifetime(report.HazardType).TotalHours * 2);
            var maxExpiry = report.CreatedAt.AddHours(maxHours);
            var newExpiry = report.ExpiresAt.AddHours(1);

            report.ExpiresAt = newExpiry > maxExpiry ? maxExpiry : newExpiry;
            report.CorroborationCount++;
            report.LastCorroboratedAt = now;
            if (report.Status != "Active")
            {
                report.Status = "Active";
            }
            TrendingScoreCalculator.Apply(report, now);
            message = $"{report.HazardType} incident still active. Validity extended until {report.ExpiresAt:HH:mm} UTC.";
        }
        else
        {
            // Mark as receding/clearing and cool down trending state
            report.Status = "Receding";
            report.ExpiresAt = now.AddMinutes(20);
            report.IsTrending = false;
            report.TrendScore = 0m;
            message = $"{report.HazardType} subsidence/clearing confirmed. Status updated to Receding.";
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Report {ReportId} confirmed (StillFlooded={StillFlooded}). New status={Status}, corroborations={Corroborations}, trending={IsTrending}, expires={ExpiresAt}",
            id, request.StillFlooded, report.Status, report.CorroborationCount, report.IsTrending, report.ExpiresAt);

        return new ConfirmReportResponseDto(
            ReportId: report.Id,
            Status: report.Status,
            ExpiresAt: report.ExpiresAt,
            Message: message
        );
    }

    public async Task<IReadOnlyList<FloodReportResponseDto>> GetTrendingHotspotsAsync(
        int limit = 10,
        string? hazardType = null,
        string? city = null,
        CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        var effectiveLimit = Math.Clamp(limit, 1, 50);

        var query = dbContext.FloodReports
            .AsNoTracking()
            .Where(r => r.Status == "Active" && r.ExpiresAt > now && r.IsTrending);

        if (!string.IsNullOrWhiteSpace(hazardType) &&
            !hazardType.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            var normalizedHazard = FloodReport.NormalizeHazardType(hazardType);
            query = query.Where(r => r.HazardType == normalizedHazard);
        }

        if (!string.IsNullOrWhiteSpace(city))
        {
            var cityFilter = city.Trim().ToLowerInvariant();
            query = query.Where(r => r.City.ToLower().Contains(cityFilter));
        }

        var trendingReports = await query
            .OrderByDescending(r => r.TrendScore)
            .ThenByDescending(r => r.CorroborationCount)
            .ThenByDescending(r => r.LastCorroboratedAt ?? r.CreatedAt)
            .Take(effectiveLimit)
            .ToListAsync(cancellationToken);

        return trendingReports.Select(r => MapToDto(r, distanceMeters: null)).ToList();
    }

    private static FloodReportResponseDto MapToDto(FloodReport report, double? distanceMeters)
    {
        return new FloodReportResponseDto(
            Id: report.Id,
            ReporterAlias: report.ReporterAlias,
            RawDescription: report.RawDescription,
            ExtractedLocationName: report.ExtractedLocationName,
            Barangay: report.Barangay,
            City: report.City,
            Latitude: report.Coordinates.Y,
            Longitude: report.Coordinates.X,
            EstimatedDepthInches: report.EstimatedDepthInches,
            DepthCategory: report.DepthCategory,
            PassableMotorcycle: report.PassableMotorcycle,
            PassableSedan: report.PassableSedan,
            PassableSuvJeepney: report.PassableSuvJeepney,
            AiConfidenceScore: report.AiConfidenceScore,
            ImageUrl: report.ImageUrl,
            Status: report.Status,
            CreatedAt: report.CreatedAt,
            ExpiresAt: report.ExpiresAt,
            DistanceMeters: distanceMeters,
            HazardType: report.HazardType,
            SeverityLevel: report.SeverityLevel,
            FireAlarmLevel: report.FireAlarmLevel,
            Magnitude: report.Magnitude,
            IsRoadBlocked: report.IsRoadBlocked,
            SourceTier: report.SourceTier,
            SourceName: report.SourceName,
            SourceDomain: report.SourceDomain,
            SourceUrl: report.SourceUrl,
            CorroborationCount: report.CorroborationCount,
            IsTrending: report.IsTrending,
            TrendScore: report.TrendScore
        );
    }
}
