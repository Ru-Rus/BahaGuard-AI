using BahaGuard.Api.Hubs;
using BahaGuard.Api.Security;
using BahaGuard.Application.DTOs;
using BahaGuard.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.SignalR;

namespace BahaGuard.Api.Controllers;

[ApiController]
[Route("api/help-board")]
[Produces("application/json")]
public class HelpBoardController(
    IHelpBoardService helpBoardService,
    IHubContext<FloodAlertHub, IFloodAlertClient>? hubContext = null) : ControllerBase
{
    /// <summary>
    /// Lists active community rescue, supply, shelter, and relief drive posts persisted in SQL Server.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<HelpRequestDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetActive(
        [FromQuery] string? category = null,
        [FromQuery] string? city = null,
        CancellationToken cancellationToken = default)
    {
        var items = await helpBoardService.GetActiveRequestsAsync(category, city, cancellationToken);
        return Ok(items);
    }

    /// <summary>
    /// Post a new community rescue/relief request or shelter offer (persisted + live SignalR broadcast, auto-expires after 24h).
    /// </summary>
    [HttpPost]
    [EnableRateLimiting("ReportsPostPolicy")]
    [ProducesResponseType(typeof(HelpRequestDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Create(
        [FromBody] CreateHelpRequestDto request,
        CancellationToken cancellationToken = default)
    {
        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var created = await helpBoardService.CreateRequestAsync(request, cancellationToken);
        if (hubContext != null)
        {
            await hubContext.Clients.All.ReceiveHelpBoardUpdate(created);
        }

        return Created($"/api/help-board/{created.Id}", created);
    }

    /// <summary>
    /// Mark a community help post as resolved/fulfilled and broadcast update in real time.
    /// </summary>
    [HttpPost("{id:guid}/resolve")]
    [ProducesResponseType(typeof(HelpRequestDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Resolve(Guid id, CancellationToken cancellationToken = default)
    {
        var updated = await helpBoardService.ResolveRequestAsync(id, cancellationToken);
        if (updated == null)
        {
            return Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                detail: $"Help board entry '{id}' was not found.");
        }

        if (hubContext != null)
        {
            await hubContext.Clients.All.ReceiveHelpBoardUpdate(updated);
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
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken = default)
    {
        var deleted = await helpBoardService.DeleteRequestAsync(id, cancellationToken);
        return deleted
            ? NoContent()
            : Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                detail: $"Help board entry '{id}' was not found.");
    }
}
