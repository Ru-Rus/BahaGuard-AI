using System.ComponentModel.DataAnnotations;
using BahaGuard.Application.DTOs;
using BahaGuard.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace BahaGuard.Api.Controllers;

[ApiController]
[Route("api/advisories")]
[Produces("application/json")]
public class AdvisoriesController(IOfficialAdvisoryService advisoryService) : ControllerBase
{
    /// <summary>
    /// Live official Philippine government disaster advisories (PAGASA, NDRRMC, PHIVOLCS, MMDA, BFP, MGB).
    /// </summary>
    [HttpGet("official")]
    [ProducesResponseType(typeof(IReadOnlyList<OfficialAdvisoryDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetOfficial(
        [FromQuery, Range(1, 30)] int limit = 10,
        CancellationToken cancellationToken = default)
    {
        var advisories = await advisoryService.GetOfficialAdvisoriesAsync(limit, cancellationToken);
        return Ok(advisories);
    }
}
