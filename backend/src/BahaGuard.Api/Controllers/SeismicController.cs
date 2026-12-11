using System.ComponentModel.DataAnnotations;
using BahaGuard.Application.DTOs;
using BahaGuard.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace BahaGuard.Api.Controllers;

[ApiController]
[Route("api/seismic")]
[Produces("application/json")]
public class SeismicController(ISeismicFeedService seismicFeedService) : ControllerBase
{
    /// <summary>
    /// Live recent earthquakes within the Philippine Area of Responsibility (cached for 5 minutes).
    /// </summary>
    [HttpGet("recent")]
    [ProducesResponseType(typeof(IReadOnlyList<SeismicEventDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetRecent(
        [FromQuery, Range(1, 30)] int days = 7,
        [FromQuery, Range(1.0, 9.0)] double minMagnitude = 3.0,
        CancellationToken cancellationToken = default)
    {
        var quakes = await seismicFeedService.GetRecentPhilippineQuakesAsync(days, minMagnitude, cancellationToken);
        return Ok(quakes);
    }
}
