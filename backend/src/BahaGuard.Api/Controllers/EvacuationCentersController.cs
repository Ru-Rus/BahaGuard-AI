using System.ComponentModel.DataAnnotations;
using BahaGuard.Application.DTOs;
using BahaGuard.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace BahaGuard.Api.Controllers;

[ApiController]
[Route("api/evacuation-centers")]
[Produces("application/json")]
public class EvacuationCentersController(IEvacuationCenterService evacuationCenterService) : ControllerBase
{
    /// <summary>
    /// Lists nearby Philippine LGU &amp; regional evacuation shelters with real-time hazard proximity checks.
    /// </summary>
    [HttpGet("nearby")]
    [ProducesResponseType(typeof(IReadOnlyList<EvacuationCenterDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetNearby(
        [FromQuery, Range(-90.0, 90.0)] double lat = 14.5995,
        [FromQuery, Range(-180.0, 180.0)] double lng = 120.9842,
        [FromQuery, Range(1000.0, 200000.0)] double radiusMeters = 25000.0,
        [FromQuery] bool onlyHazardFree = false,
        CancellationToken cancellationToken = default)
    {
        var centers = await evacuationCenterService.GetNearbyCentersAsync(
            lat, lng, radiusMeters, onlyHazardFree, cancellationToken);
        return Ok(centers);
    }

    /// <summary>
    /// Finds the closest hazard-free evacuation shelter to the user's current coordinates.
    /// </summary>
    [HttpGet("nearest-safe")]
    [ProducesResponseType(typeof(EvacuationCenterDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetNearestSafe(
        [FromQuery, Range(-90.0, 90.0)] double lat = 14.5995,
        [FromQuery, Range(-180.0, 180.0)] double lng = 120.9842,
        CancellationToken cancellationToken = default)
    {
        var center = await evacuationCenterService.GetNearestSafeCenterAsync(lat, lng, cancellationToken);
        if (center == null)
        {
            return Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "No evacuation centers available",
                detail: "Could not locate an evacuation center.");
        }

        return Ok(center);
    }
}
