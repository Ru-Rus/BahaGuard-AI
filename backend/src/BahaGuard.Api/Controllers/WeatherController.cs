using BahaGuard.Application.DTOs;
using BahaGuard.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace BahaGuard.Api.Controllers;

[ApiController]
[Route("api/weather")]
[Produces("application/json")]
public class WeatherController(IPhWeatherService weatherService) : ControllerBase
{
    /// <summary>
    /// Live rainfall, wind, and temperature telemetry across 6 major Philippine regional hubs (cached 10 min).
    /// </summary>
    [HttpGet("ph-status")]
    [ProducesResponseType(typeof(IReadOnlyList<RegionalWeatherDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPhRegionalStatus(CancellationToken cancellationToken = default)
    {
        var hubs = await weatherService.GetPhilippineRegionalStatusAsync(cancellationToken);
        return Ok(hubs);
    }
}
