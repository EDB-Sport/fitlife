using BookingService.Application;
using BookingService.Domain;
using FitLife.OpenApi;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BookingService.Api;

/// <summary>
/// One class session by its id (#1293, <see cref="GetClassSessionQueryHandler"/>), as a row of the class schedule. The MCP server's
/// confirmation step names the class session a member is about to change with it.
/// </summary>
[ApiController]
[Route("class-sessions")]
public sealed class ClassSessionController : ControllerBase
{
    /// <summary>
    /// One class session by its id, with names and free seats, as a row of the class schedule. No login needed. Any class session,
    /// wherever its start: a member may hold a reservation on one outside the class schedule's window.
    /// </summary>
    /// <param name="id">The class session.</param>
    /// <param name="getClassSession">Reads the class session.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <response code="404">No such class session (code ClassSessionNotFound).</response>
    [HttpGet("{id:guid}")]
    [AllowAnonymous]
    [ProblemCodes(StatusCodes.Status404NotFound, nameof(CancelClassSessionOutcome.ClassSessionNotFound))]
    [ProducesResponseType<ClassSessionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<ClassSessionResponse>> GetClassSession(
        Guid id, [FromServices] GetClassSessionQueryHandler getClassSession, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(getClassSession);
        ClassSessionSummary? classSession = await getClassSession.Handle(new GetClassSessionQuery(id), cancellationToken).ConfigureAwait(false);
        if (classSession is null)
        {
            return ReservationProblems.Create(this, StatusCodes.Status404NotFound, "No such class session.", nameof(CancelClassSessionOutcome.ClassSessionNotFound));
        }

        return Ok(ClassSessionResponse.Of(classSession));
    }
}
