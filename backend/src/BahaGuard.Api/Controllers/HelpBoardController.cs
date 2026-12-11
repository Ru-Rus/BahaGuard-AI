using BahaGuard.Api.Security;
using BahaGuard.Application.DTOs;
using BahaGuard.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace BahaGuard.Api.Controllers;

[ApiController]
[Route("api/help-board")]
[Produces("application/json")]
public class HelpBoardController(IHelpBoardService helpBoardService) : ControllerBase
{
    /// <summary>
    /// Lists active community rescue, supply, shelter, and relief drive posts.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<HelpRequestDto>), StatusCodes.Status200OK)]
    public IActionResult GetActive(
        [FromQuery] string? category = null,
        [FromQuery] string? city = null)
    {
        return Ok(helpBoardService.GetActiveRequests(category, city));
    }

    /// <summary>
    /// Post a new community rescue/relief request or shelter offer (rate-limited, auto-expires after 24h).
    /// </summary>
    [HttpPost]
    [EnableRateLimiting("ReportsPostPolicy")]
    [ProducesResponseType(typeof(HelpRequestDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public IActionResult Create([FromBody] CreateHelpRequestDto request)
    {
        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var created = helpBoardService.CreateRequest(request);
        return Created($"/api/help-board/{created.Id}", created);
    }

    /// <summary>
    /// Mark a community help post as resolved/fulfilled.
    /// </summary>
    [HttpPost("{id:guid}/resolve")]
    [ProducesResponseType(typeof(HelpRequestDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public IActionResult Resolve(Guid id)
    {
        var updated = helpBoardService.ResolveRequest(id);
        if (updated == null)
        {
            return Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                detail: $"Help board entry '{id}' was not found.");
        }

        return Ok(updated);
    }

    /// <summary>
    /// Admin moderation endpoint to remove a spam or inappropriate help-board entry.
    /// </summary>
    [HttpDelete("{id:guid}")]
    [AdminApiKey]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public IActionResult Delete(Guid id)
    {
        return helpBoardService.DeleteRequest(id)
            ? NoContent()
            : Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                detail: $"Help board entry '{id}' was not found.");
    }
}
