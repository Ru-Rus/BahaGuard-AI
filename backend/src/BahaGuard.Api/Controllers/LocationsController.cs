using BahaGuard.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace BahaGuard.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Produces("application/json")]
public class LocationsController(IPhGeocodingService geocodingService) : ControllerBase
{
    /// <summary>
    /// Searches Philippine cities, barangays, highways, and landmarks for nationwide map navigation and property audits.
    /// </summary>
    [HttpGet("search")]
    [ProducesResponseType(typeof(IReadOnlyList<GeocodingResultDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Search(
        [FromQuery] string q,
        [FromQuery] int limit = 5,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(q))
        {
            return Ok(Array.Empty<GeocodingResultDto>());
        }

        var results = await geocodingService.SearchAsync(q, limit, cancellationToken);
        return Ok(results);
    }
}
