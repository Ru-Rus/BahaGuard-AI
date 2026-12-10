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

    public async Task<IncidentSummaryDto> GetIncidentSummaryAsync(
        CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;

        var active = await dbContext.FloodReports
            .AsNoTracking()
            .Where(r => r.Status == "Active" && r.ExpiresAt > now)
            .Select(r => new
            {
                r.HazardType,
                r.SourceTier,
                r.IsTrending,
                r.SeverityLevel
            })
            .ToListAsync(cancellationToken);

        var byHazard = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["Flood"] = 0,
            ["Fire"] = 0,
            ["Landslide"] = 0,
            ["Earthquake"] = 0,
            ["Roadblock"] = 0
        };

        var byTier = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["OfficialAgency"] = 0,
            ["AccreditedNews"] = 0,
            ["CitizenReport"] = 0
        };

        var trendingCount = 0;
        var criticalCount = 0;

        foreach (var item in active)
        {
            var hazard = FloodReport.NormalizeHazardType(item.HazardType);
            byHazard[hazard] = byHazard.GetValueOrDefault(hazard) + 1;

            var tier = string.IsNullOrWhiteSpace(item.SourceTier) ? "CitizenReport" : item.SourceTier;
            byTier[tier] = byTier.GetValueOrDefault(tier) + 1;

            if (item.IsTrending) trendingCount++;
            if (string.Equals(item.SeverityLevel, "Critical", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(item.SeverityLevel, "High", StringComparison.OrdinalIgnoreCase))
            {
                criticalCount++;
            }
        }

        return new IncidentSummaryDto(
            TotalActive: active.Count,
            TrendingCount: trendingCount,
            CriticalCount: criticalCount,
            ByHazardType: byHazard,
            BySourceTier: byTier,
            GeneratedAtUtc: now);
    }

    public async Task<RouteCheckResponseDto> CheckRouteHazardsAsync(
        RouteCheckRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        var bufferMeters = Math.Clamp(request.BufferMeters, 100.0, 5000.0);
        var vehicle = string.IsNullOrWhiteSpace(request.VehicleType) ? "Sedan" : request.VehicleType.Trim();

        var activeReports = await dbContext.FloodReports
            .AsNoTracking()
            .Where(r => r.Status == "Active" && r.ExpiresAt > now)
            .ToListAsync(cancellationToken);

        var polyline = request.Waypoints is { Count: >= 2 }
            ? request.Waypoints
            : [
                new RouteCoordinateDto(request.StartLatitude, request.StartLongitude),
                new RouteCoordinateDto(request.EndLatitude, request.EndLongitude)
              ];

        var routeDistanceMeters = 0.0;
        for (var i = 0; i < polyline.Count - 1; i++)
        {
            routeDistanceMeters += CalculateHaversineMeters(
                polyline[i].Latitude, polyline[i].Longitude,
                polyline[i + 1].Latitude, polyline[i + 1].Longitude);
        }

        var matches = new List<RouteHazardMatchDto>();

        foreach (var report in activeReports)
        {
            var distanceToSegment = double.MaxValue;
            for (var i = 0; i < polyline.Count - 1; i++)
            {
                var d = DistancePointToSegmentMeters(
                    report.Coordinates.Y, report.Coordinates.X,
                    polyline[i].Latitude, polyline[i].Longitude,
                    polyline[i + 1].Latitude, polyline[i + 1].Longitude);
                if (d < distanceToSegment)
                {
                    distanceToSegment = d;
                }
            }

            if (distanceToSegment > bufferMeters)
            {
                continue;
            }

            var (isBlocking, reason) = EvaluateRouteHazard(report, vehicle);
            matches.Add(new RouteHazardMatchDto(
                Report: MapToDto(report, Math.Round(distanceToSegment, 1)),
                DistanceToRouteMeters: Math.Round(distanceToSegment, 1),
                IsBlocking: isBlocking,
                Reason: reason));
        }

        var ordered = matches
            .OrderByDescending(m => m.IsBlocking)
            .ThenBy(m => m.DistanceToRouteMeters)
            .ToList();

        var blockingCount = ordered.Count(m => m.IsBlocking);
        var riskLevel = blockingCount > 0 ? "Avoid" : ordered.Count > 0 ? "Caution" : "Safe";
        var isSafe = blockingCount == 0;

        var summary = riskLevel switch
        {
            "Avoid" => $"{blockingCount} blocking hazard(s) detected along your corridor for {vehicle}. Consider rerouting.",
            "Caution" => $"{ordered.Count} active hazard(s) detected near your route. Proceed with caution.",
            _ => $"No active hazards detected within {Math.Round(bufferMeters)}m of your corridor."
        };

        return new RouteCheckResponseDto(
            IsSafe: isSafe,
            RiskLevel: riskLevel,
            Summary: summary,
            RouteDistanceKm: Math.Round(routeDistanceMeters / 1000.0, 2),
            BufferMeters: bufferMeters,
            TotalHazardsOnRoute: ordered.Count,
            BlockingHazardsCount: blockingCount,
            Hazards: ordered);
    }

    public async Task<IReadOnlyList<FloodReportResponseDto>> GetActiveReportsAsync(
        int limit = 100,
        CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        var effectiveLimit = Math.Clamp(limit, 1, 200);

        var reports = await dbContext.FloodReports
            .AsNoTracking()
            .Where(r => r.Status == "Active" && r.ExpiresAt > now)
            .OrderByDescending(r => r.CreatedAt)
            .Take(effectiveLimit)
            .ToListAsync(cancellationToken);

        return reports.Select(r => MapToDto(r, distanceMeters: null)).ToList();
    }

    public async Task<ConfirmReportResponseDto> DismissReportAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var report = await dbContext.FloodReports
            .FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

        if (report == null)
        {
            throw new KeyNotFoundException($"Incident report with ID '{id}' was not found.");
        }

        var now = DateTimeOffset.UtcNow;
        report.Status = "Dismissed";
        report.IsTrending = false;
        report.TrendScore = 0m;
        report.ExpiresAt = now;

        await dbContext.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Report {ReportId} dismissed by administrator.", id);

        return new ConfirmReportResponseDto(
            ReportId: report.Id,
            Status: report.Status,
            ExpiresAt: report.ExpiresAt,
            Message: "Report dismissed and removed from active map.");
    }

    public async Task<IncidentAnalyticsDto> GetIncidentAnalyticsAsync(
        int days = 7,
        CancellationToken cancellationToken = default)
    {
        var windowDays = Math.Clamp(days, 1, 90);
        var now = DateTimeOffset.UtcNow;
        var since = now.AddDays(-windowDays);

        var rows = await dbContext.FloodReports
            .AsNoTracking()
            .Where(r => r.CreatedAt >= since && r.Status != "Dismissed")
            .Select(r => new
            {
                r.HazardType,
                r.SourceTier,
                r.City,
                r.SeverityLevel,
                r.Status,
                r.ExpiresAt,
                r.CreatedAt
            })
            .ToListAsync(cancellationToken);

        var byHazard = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["Flood"] = 0,
            ["Fire"] = 0,
            ["Landslide"] = 0,
            ["Earthquake"] = 0,
            ["Roadblock"] = 0
        };

        var byTier = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["OfficialAgency"] = 0,
            ["AccreditedNews"] = 0,
            ["CitizenReport"] = 0
        };

        var cityMap = new Dictionary<string, (int Count, int Critical)>(StringComparer.OrdinalIgnoreCase);

        // Pre-populate daily buckets in chronological order
        var bucketDates = Enumerable.Range(0, windowDays)
            .Select(offset => now.UtcDateTime.Date.AddDays(-(windowDays - 1 - offset)))
            .ToList();

        var dayCounts = bucketDates.ToDictionary(
            d => d.ToString("yyyy-MM-dd"),
            _ => new int[5]); // 0=Flood, 1=Fire, 2=Landslide, 3=Earthquake, 4=Roadblock

        var activeCount = 0;
        var verifiedCount = 0;

        foreach (var row in rows)
        {
            var hazard = FloodReport.NormalizeHazardType(row.HazardType);
            byHazard[hazard] = byHazard.GetValueOrDefault(hazard) + 1;

            var tier = string.IsNullOrWhiteSpace(row.SourceTier) ? "CitizenReport" : row.SourceTier;
            byTier[tier] = byTier.GetValueOrDefault(tier) + 1;

            if (string.Equals(tier, "OfficialAgency", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(tier, "AccreditedNews", StringComparison.OrdinalIgnoreCase))
            {
                verifiedCount++;
            }

            if (row.Status == "Active" && row.ExpiresAt > now)
            {
                activeCount++;
            }

            var cityName = string.IsNullOrWhiteSpace(row.City) ? "Unknown" : row.City.Trim();
            var isCrit = string.Equals(row.SeverityLevel, "Critical", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(row.SeverityLevel, "High", StringComparison.OrdinalIgnoreCase);
            var prev = cityMap.GetValueOrDefault(cityName);
            cityMap[cityName] = (prev.Count + 1, prev.Critical + (isCrit ? 1 : 0));

            var dateKey = row.CreatedAt.UtcDateTime.ToString("yyyy-MM-dd");
            if (dayCounts.TryGetValue(dateKey, out var arr))
            {
                var idx = hazard switch
                {
                    "Fire" => 1,
                    "Landslide" => 2,
                    "Earthquake" => 3,
                    "Roadblock" => 4,
                    _ => 0
                };
                arr[idx]++;
            }
        }

        var topCities = cityMap
            .OrderByDescending(kv => kv.Value.Count)
            .ThenByDescending(kv => kv.Value.Critical)
            .Take(10)
            .Select(kv => new CityIncidentCountDto(kv.Key, kv.Value.Count, kv.Value.Critical))
            .ToList();

        var dailyTrend = bucketDates.Select(d =>
        {
            var key = d.ToString("yyyy-MM-dd");
            var arr = dayCounts[key];
            return new DailyIncidentBucketDto(
                Date: key,
                Total: arr[0] + arr[1] + arr[2] + arr[3] + arr[4],
                Flood: arr[0],
                Fire: arr[1],
                Landslide: arr[2],
                Earthquake: arr[3],
                Roadblock: arr[4]);
        }).ToList();

        var verifiedPct = rows.Count == 0 ? 0.0 : Math.Round((double)verifiedCount * 100.0 / rows.Count, 1);

        return new IncidentAnalyticsDto(
            WindowDays: windowDays,
            TotalIncidents: rows.Count,
            ActiveIncidents: activeCount,
            VerifiedPercentage: verifiedPct,
            ByHazardType: byHazard,
            BySourceTier: byTier,
            TopCities: topCities,
            DailyTrend: dailyTrend,
            GeneratedAtUtc: now);
    }

    public async Task<IReadOnlyList<FloodReportResponseDto>> GetExportableActiveReportsAsync(
        string? hazardType = null,
        CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        var query = dbContext.FloodReports
            .AsNoTracking()
            .Where(r => r.Status == "Active" && r.ExpiresAt > now);

        if (!string.IsNullOrWhiteSpace(hazardType) &&
            !hazardType.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            var normalized = FloodReport.NormalizeHazardType(hazardType);
            query = query.Where(r => r.HazardType == normalized);
        }

        var reports = await query
            .OrderByDescending(r => r.CreatedAt)
            .Take(500)
            .ToListAsync(cancellationToken);

        return reports.Select(r => MapToDto(r, distanceMeters: null)).ToList();
    }

    private static (bool IsBlocking, string Reason) EvaluateRouteHazard(FloodReport report, string vehicle)
    {
        if (report.IsRoadBlocked)
        {
            return (true, $"{report.HazardType} reported with road closure/obstruction.");
        }

        return report.HazardType switch
        {
            "Fire" => (true, string.IsNullOrWhiteSpace(report.FireAlarmLevel)
                ? "Active fire incident near corridor."
                : $"Active fire ({report.FireAlarmLevel}) near corridor."),
            "Landslide" => (true, "Active landslide hazard reported along corridor."),
            "Roadblock" => (true, "Roadblock or fallen tree obstruction reported."),
            "Earthquake" => report.Magnitude is >= 4.5 ||
                string.Equals(report.SeverityLevel, "High", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(report.SeverityLevel, "Critical", StringComparison.OrdinalIgnoreCase)
                ? (true, $"Significant seismic event (M{report.Magnitude?.ToString("0.0") ?? "4.5+"}) near corridor.")
                : (false, "Minor seismic report logged nearby."),
            _ => EvaluateFloodPassability(report, vehicle)
        };
    }

    private static (bool IsBlocking, string Reason) EvaluateFloodPassability(FloodReport report, string vehicle)
    {
        var v = vehicle.ToLowerInvariant();
        if (v.Contains("motor") && !report.PassableMotorcycle)
        {
            return (true, $"Not passable to motorcycles ({report.DepthCategory}, ~{report.EstimatedDepthInches} in).");
        }
        if ((v.Contains("sedan") || v == "car") && !report.PassableSedan)
        {
            return (true, $"Not passable to sedans ({report.DepthCategory}, ~{report.EstimatedDepthInches} in).");
        }
        if ((v.Contains("suv") || v.Contains("jeep")) && !report.PassableSuvJeepney)
        {
            return (true, $"Not passable to SUVs/Jeepneys ({report.DepthCategory}, ~{report.EstimatedDepthInches} in).");
        }
        if (v.Contains("truck") && report.EstimatedDepthInches >= 36)
        {
            return (true, $"Deep floodwaters (~{report.EstimatedDepthInches} in) hazardous even for trucks.");
        }

        return (false, $"Passable with caution for {vehicle} ({report.DepthCategory}, ~{report.EstimatedDepthInches} in).");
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

    private static double DistancePointToSegmentMeters(
        double pLat, double pLng,
        double aLat, double aLng,
        double bLat, double bLng)
    {
        const double metersPerDegLat = 111320.0;
        var refLatRad = ((aLat + bLat) / 2.0) * Math.PI / 180.0;
        var metersPerDegLng = metersPerDegLat * Math.Cos(refLatRad);

        var ax = aLng * metersPerDegLng;
        var ay = aLat * metersPerDegLat;
        var bx = bLng * metersPerDegLng;
        var by = bLat * metersPerDegLat;
        var px = pLng * metersPerDegLng;
        var py = pLat * metersPerDegLat;

        var dx = bx - ax;
        var dy = by - ay;
        var lenSq = dx * dx + dy * dy;

        if (lenSq < 1e-6)
        {
            return double.Hypot(px - ax, py - ay);
        }

        var t = Math.Clamp(((px - ax) * dx + (py - ay) * dy) / lenSq, 0.0, 1.0);
        var projX = ax + t * dx;
        var projY = ay + t * dy;

        return double.Hypot(px - projX, py - projY);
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
