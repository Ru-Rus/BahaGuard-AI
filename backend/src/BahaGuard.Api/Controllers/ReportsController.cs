using System.ComponentModel.DataAnnotations;
using BahaGuard.Api.Hubs;
using BahaGuard.Api.Security;
using BahaGuard.Application.DTOs;
using BahaGuard.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.SignalR;

namespace BahaGuard.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Produces("application/json")]
public class ReportsController(
    IFloodReportService floodReportService,
    IHubContext<FloodAlertHub, IFloodAlertClient> hubContext,
    IWebHostEnvironment environment,
    ILogger<ReportsController> logger,
    IAlertWebhookService? alertWebhookService = null) : ControllerBase
{
    private static readonly HashSet<string> AllowedImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp"
    };

    private static readonly HashSet<string> AllowedMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/jpeg", "image/png", "image/webp"
    };

    private const long MaxFileSizeBytes = 10 * 1024 * 1024; // 10MB limit

    /// <summary>
    /// Submit a flood incident report with GPS coordinates, Taglish description, and optional photo.
    /// Evaluated by AI and broadcast to nearby commuters in real time.
    /// </summary>
    [HttpPost]
    [Consumes("multipart/form-data")]
    [EnableRateLimiting("ReportsPostPolicy")]
    [ProducesResponseType(typeof(FloodReportResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> CreateReport(
        [FromForm] CreateReportFormRequest request,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        string? savedImageUrl = null;
        Stream? imageStream = null;
        string? mimeType = null;

        if (request.Photo != null && request.Photo.Length > 0)
        {
            if (request.Photo.Length > MaxFileSizeBytes)
            {
                return Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Invalid file size",
                    detail: "Uploaded photo exceeds the 10MB maximum limit.");
            }

            var extension = Path.GetExtension(request.Photo.FileName);
            if (string.IsNullOrEmpty(extension) || !AllowedImageExtensions.Contains(extension))
            {
                return Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Invalid file format",
                    detail: "Only JPG, PNG, and WEBP image formats are accepted.");
            }

            if (!AllowedMimeTypes.Contains(request.Photo.ContentType))
            {
                return Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Invalid content type",
                    detail: "File MIME type does not match supported image formats.");
            }

            // Magic-byte signature check to prevent spoofed file uploads
            await using (var validationStream = request.Photo.OpenReadStream())
            {
                if (!BahaGuard.Api.Security.ImageUploadValidator.HasValidImageSignature(validationStream))
                {
                    return Problem(
                        statusCode: StatusCodes.Status400BadRequest,
                        title: "Invalid image signature",
                        detail: "Uploaded file header does not match a valid JPEG, PNG, or WEBP image.");
                }
            }

            // Save uploaded photo securely
            var uploadsFolder = Path.Combine(environment.WebRootPath ?? Path.Combine(Directory.GetCurrentDirectory(), "uploads"), "reports");
            Directory.CreateDirectory(uploadsFolder);

            var safeFileName = $"{Guid.NewGuid():N}{extension}";
            var filePath = Path.Combine(uploadsFolder, safeFileName);

            await using (var fileStream = new FileStream(filePath, FileMode.Create))
            {
                await request.Photo.CopyToAsync(fileStream, cancellationToken);
            }

            savedImageUrl = $"/uploads/reports/{safeFileName}";
            imageStream = request.Photo.OpenReadStream();
            mimeType = request.Photo.ContentType;
        }

        try
        {
            var dto = new CreateFloodReportDto(
                RawDescription: request.RawDescription,
                Latitude: request.Latitude,
                Longitude: request.Longitude,
                ReporterAlias: request.ReporterAlias,
                Barangay: request.Barangay,
                City: string.IsNullOrWhiteSpace(request.City) ? "Manila" : request.City.Trim(),
                ImageUrl: savedImageUrl,
                HazardType: request.HazardType,
                FireAlarmLevel: request.FireAlarmLevel,
                IsRoadBlocked: request.IsRoadBlocked
            );

            var createdReport = await floodReportService.CreateReportAsync(
                dto,
                imageStream,
                mimeType,
                cancellationToken);

            // Broadcast to SignalR city alert subscribers
            var cityGroup = createdReport.City.Trim().ToLowerInvariant();
            await hubContext.Clients.Group(cityGroup).ReceiveNewFloodReport(createdReport);

            return CreatedAtAction(nameof(GetById), new { id = createdReport.Id }, createdReport);
        }
        catch (ArgumentException ex)
        {
            logger.LogWarning(ex, "Flood report validation or AI rejection: {Message}", ex.Message);
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Report rejected by flood analyzer",
                detail: ex.Message);
        }
        finally
        {
            if (imageStream != null)
            {
                await imageStream.DisposeAsync();
            }
        }
    }

    /// <summary>
    /// Submit a flood incident report with JSON payload (no photo).
    /// Evaluated by AI and broadcast to nearby commuters in real time.
    /// </summary>
    [HttpPost]
    [Consumes("application/json")]
    [ActionName("CreateReportJson")]
    [EnableRateLimiting("ReportsPostPolicy")]
    [ProducesResponseType(typeof(FloodReportResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> CreateReportJson(
        [FromBody] CreateFloodReportDto request,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        try
        {
            var createdReport = await floodReportService.CreateReportAsync(
                request,
                imageStream: null,
                mimeType: null,
                cancellationToken);

            var cityGroup = createdReport.City.Trim().ToLowerInvariant();
            await hubContext.Clients.Group(cityGroup).ReceiveNewFloodReport(createdReport);

            return CreatedAtAction(nameof(GetById), new { id = createdReport.Id }, createdReport);
        }
        catch (ArgumentException ex)
        {
            logger.LogWarning(ex, "Flood report validation or AI rejection: {Message}", ex.Message);
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Report rejected by flood analyzer",
                detail: ex.Message);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to create flood report from JSON submission.");
            return Problem(
                statusCode: StatusCodes.Status500InternalServerError,
                title: "Failed to process flood report",
                detail: ex.Message);
        }
    }

    /// <summary>
    /// Find active flood reports within a radius (in meters) of GPS coordinates, with optional vehicle passability filter.
    /// </summary>
    [HttpGet("nearby")]
    [ProducesResponseType(typeof(IReadOnlyList<FloodReportResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetNearby(
        [FromQuery, Range(-90.0, 90.0)] double lat,
        [FromQuery, Range(-180.0, 180.0)] double lng,
        [FromQuery, Range(10.0, 50000.0)] double radiusMeters = 1000,
        [FromQuery] string? vehicleType = null,
        [FromQuery] string? hazardType = null,
        [FromQuery] string? sourceTier = null,
        CancellationToken cancellationToken = default)
    {
        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var query = new NearbyReportsQuery(
            Latitude: lat,
            Longitude: lng,
            RadiusMeters: radiusMeters,
            VehicleType: vehicleType,
            HazardType: hazardType,
            SourceTier: sourceTier
        );

        var reports = await floodReportService.GetNearbyReportsAsync(query, cancellationToken);
        return Ok(reports);
    }

    /// <summary>
    /// Retrieve top active trending hazard hotspots ranked by corroboration velocity, credibility, and severity.
    /// </summary>
    [HttpGet("trending")]
    [HttpGet("/api/incidents/trending")]
    [ProducesResponseType(typeof(IReadOnlyList<FloodReportResponseDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetTrending(
        [FromQuery] int limit = 10,
        [FromQuery] string? hazardType = null,
        [FromQuery] string? city = null,
        CancellationToken cancellationToken = default)
    {
        var hotspots = await floodReportService.GetTrendingHotspotsAsync(limit, hazardType, city, cancellationToken);
        return Ok(hotspots);
    }

    /// <summary>
    /// Retrieve a specific flood report by its unique ID.
    /// </summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(FloodReportResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var report = await floodReportService.GetByIdAsync(id, cancellationToken);
        if (report == null)
        {
            return Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                detail: $"Flood report with ID '{id}' was not found.");
        }

        return Ok(report);
    }

    /// <summary>
    /// Crowdsourced upvote or subsidence report to extend validity or mark receding.
    /// Broadcasts real-time status update (and trending alert if promoted) to connected map clients.
    /// </summary>
    [HttpPost("{id:guid}/confirm")]
    [ProducesResponseType(typeof(ConfirmReportResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ConfirmReport(
        Guid id,
        [FromBody] ConfirmReportRequestDto request,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await floodReportService.ConfirmReportAsync(id, request, cancellationToken);

            // Broadcast status change to all connected SignalR clients
            await hubContext.Clients.All.ReceiveReportStatusUpdate(result.ReportId, result.Status);

            // If confirmation promoted or reinforced a trending hotspot, push live trending alert
            if (request.StillFlooded)
            {
                var updated = await floodReportService.GetByIdAsync(id, cancellationToken);
                if (updated is { IsTrending: true })
                {
                    await hubContext.Clients.All.ReceiveTrendingAlert(updated);
                    if (alertWebhookService != null)
                    {
                        await alertWebhookService.NotifyIncidentAsync(updated, "Trending Hotspot Alert", cancellationToken);
                    }
                }
            }

            return Ok(result);
        }
        catch (KeyNotFoundException ex)
        {
            return Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                detail: ex.Message);
        }
    }

    /// <summary>
    /// Live nationwide summary of active incidents grouped by hazard type and source tier.
    /// </summary>
    [HttpGet("summary")]
    [HttpGet("/api/incidents/summary")]
    [ProducesResponseType(typeof(IncidentSummaryDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSummary(CancellationToken cancellationToken = default)
    {
        var summary = await floodReportService.GetIncidentSummaryAsync(cancellationToken);
        return Ok(summary);
    }

    /// <summary>
    /// Evaluate whether a commuter route corridor (Start -> Destination) intersects any active multi-hazard incidents.
    /// </summary>
    [HttpPost("/api/routes/check")]
    [ProducesResponseType(typeof(RouteCheckResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CheckRoute(
        [FromBody] RouteCheckRequestDto request,
        CancellationToken cancellationToken = default)
    {
        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var result = await floodReportService.CheckRouteHazardsAsync(request, cancellationToken);
        return Ok(result);
    }

    /// <summary>
    /// Admin moderation list of currently active nationwide incidents.
    /// </summary>
    [HttpGet("active")]
    [AdminApiKey]
    [ProducesResponseType(typeof(IReadOnlyList<FloodReportResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetActiveReports(
        [FromQuery] int limit = 100,
        CancellationToken cancellationToken = default)
    {
        var reports = await floodReportService.GetActiveReportsAsync(limit, cancellationToken);
        return Ok(reports);
    }

    /// <summary>
    /// Admin moderation endpoint to dismiss a false/spam or outdated incident report immediately.
    /// </summary>
    [HttpPost("{id:guid}/dismiss")]
    [AdminApiKey]
    [ProducesResponseType(typeof(ConfirmReportResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DismissReport(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var result = await floodReportService.DismissReportAsync(id, cancellationToken);
            await hubContext.Clients.All.ReceiveReportStatusUpdate(result.ReportId, result.Status);
            return Ok(result);
        }
        catch (KeyNotFoundException ex)
        {
            return Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                detail: ex.Message);
        }
    }

    /// <summary>
    /// Historical and real-time incident analytics across the Philippines (7-day / 30-day trend, top cities, verification ratio).
    /// </summary>
    [HttpGet("/api/incidents/analytics")]
    [ProducesResponseType(typeof(IncidentAnalyticsDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAnalytics(
        [FromQuery] int days = 7,
        CancellationToken cancellationToken = default)
    {
        var analytics = await floodReportService.GetIncidentAnalyticsAsync(days, cancellationToken);
        return Ok(analytics);
    }

    /// <summary>
    /// Open Data GeoJSON (RFC 7946) feed of active Philippine multi-hazard incidents for LGU DRRMOs, QGIS, and ArcGIS.
    /// </summary>
    [HttpGet("/api/incidents/export.geojson")]
    [Produces("application/geo+json")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> ExportGeoJson(
        [FromQuery] string? hazardType = null,
        CancellationToken cancellationToken = default)
    {
        var reports = await floodReportService.GetExportableActiveReportsAsync(hazardType, cancellationToken);

        var featureCollection = new
        {
            type = "FeatureCollection",
            generatedAtUtc = DateTimeOffset.UtcNow,
            count = reports.Count,
            features = reports.Select(r => new
            {
                type = "Feature",
                id = r.Id,
                geometry = new
                {
                    type = "Point",
                    coordinates = new[] { r.Longitude, r.Latitude }
                },
                properties = new
                {
                    hazardType = r.HazardType,
                    severityLevel = r.SeverityLevel,
                    location = r.ExtractedLocationName,
                    city = r.City,
                    barangay = r.Barangay,
                    description = r.RawDescription,
                    depthCategory = r.DepthCategory,
                    estimatedDepthInches = r.EstimatedDepthInches,
                    fireAlarmLevel = r.FireAlarmLevel,
                    magnitude = r.Magnitude,
                    isRoadBlocked = r.IsRoadBlocked,
                    sourceTier = r.SourceTier,
                    sourceName = r.SourceName,
                    sourceUrl = r.SourceUrl,
                    isTrending = r.IsTrending,
                    corroborationCount = r.CorroborationCount,
                    createdAt = r.CreatedAt,
                    expiresAt = r.ExpiresAt
                }
            })
        };

        return new JsonResult(featureCollection)
        {
            ContentType = "application/geo+json"
        };
    }

    /// <summary>
    /// Open Data CSV download of active Philippine multi-hazard incidents for spreadsheets and DRRMO reporting.
    /// </summary>
    [HttpGet("/api/incidents/export.csv")]
    [Produces("text/csv")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> ExportCsv(
        [FromQuery] string? hazardType = null,
        CancellationToken cancellationToken = default)
    {
        var reports = await floodReportService.GetExportableActiveReportsAsync(hazardType, cancellationToken);
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("Id,HazardType,SeverityLevel,City,Location,Latitude,Longitude,SourceTier,SourceName,IsTrending,Corroborations,DepthCategory,FireAlarmLevel,Magnitude,IsRoadBlocked,CreatedAt,ExpiresAt,Description");

        foreach (var r in reports)
        {
            sb.AppendLine(string.Join(",",
                EscapeCsv(r.Id.ToString()),
                EscapeCsv(r.HazardType),
                EscapeCsv(r.SeverityLevel),
                EscapeCsv(r.City),
                EscapeCsv(r.ExtractedLocationName),
                r.Latitude.ToString(System.Globalization.CultureInfo.InvariantCulture),
                r.Longitude.ToString(System.Globalization.CultureInfo.InvariantCulture),
                EscapeCsv(r.SourceTier),
                EscapeCsv(r.SourceName),
                r.IsTrending ? "true" : "false",
                r.CorroborationCount.ToString(System.Globalization.CultureInfo.InvariantCulture),
                EscapeCsv(r.DepthCategory),
                EscapeCsv(r.FireAlarmLevel),
                r.Magnitude?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty,
                r.IsRoadBlocked ? "true" : "false",
                EscapeCsv(r.CreatedAt.ToString("O")),
                EscapeCsv(r.ExpiresAt.ToString("O")),
                EscapeCsv(r.RawDescription)));
        }

        var bytes = System.Text.Encoding.UTF8.GetBytes(sb.ToString());
        return File(bytes, "text/csv; charset=utf-8", $"bahaguard-incidents-{DateTimeOffset.UtcNow:yyyyMMdd-HHmm}.csv");
    }

    private static string EscapeCsv(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        var clean = value.Replace("\r", " ").Replace("\n", " ");
        // Neutralize spreadsheet formula injection
        if (clean.Length > 0 && (clean[0] is '=' or '+' or '-' or '@'))
        {
            clean = "'" + clean;
        }
        return $"\"{clean.Replace("\"", "\"\"")}\"";
    }
}

public class CreateReportFormRequest
{
    [Required(ErrorMessage = "Description is required.")]
    [StringLength(500, MinimumLength = 3, ErrorMessage = "Description must be between 3 and 500 characters.")]
    public string RawDescription { get; set; } = string.Empty;

    [Range(-90.0, 90.0, ErrorMessage = "Latitude must be between -90 and 90 degrees.")]
    public double Latitude { get; set; }

    [Range(-180.0, 180.0, ErrorMessage = "Longitude must be between -180 and 180 degrees.")]
    public double Longitude { get; set; }

    [StringLength(50, ErrorMessage = "Reporter alias cannot exceed 50 characters.")]
    public string? ReporterAlias { get; set; }

    [StringLength(100, ErrorMessage = "Barangay cannot exceed 100 characters.")]
    public string? Barangay { get; set; }

    [StringLength(100, ErrorMessage = "City cannot exceed 100 characters.")]
    public string City { get; set; } = "Manila";

    [StringLength(30, ErrorMessage = "Hazard type cannot exceed 30 characters.")]
    public string? HazardType { get; set; }

    [StringLength(50, ErrorMessage = "Fire alarm level cannot exceed 50 characters.")]
    public string? FireAlarmLevel { get; set; }

    public bool? IsRoadBlocked { get; set; }

    public IFormFile? Photo { get; set; }
}
