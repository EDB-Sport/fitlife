using System.Diagnostics;
using BookingService.Application;
using BookingService.Domain;
using FitLife.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BookingService.Api;

/// <summary>
/// The waitlist over HTTP (#171). The rules live in <see cref="ClassSession"/>; this class only loads it, calls it, saves
/// it and turns its answer into a status code. The class schedule is <see cref="ClassScheduleController"/> and
/// reservations are <see cref="ReservationsController"/>.
/// </summary>
[ApiController]
[Route("class-sessions")]
[Tags("ClassSessions")]
public sealed class WaitlistController : ControllerBase
{
    private const string ClassSessionCancelledTitle = "The class session is cancelled.";

    private readonly IClassSessionRepository _repository;
    private readonly TimeProvider _clock;

    /// <summary>Creates the controller.</summary>
    /// <param name="repository">Where class sessions are stored.</param>
    /// <param name="clock">Tells the time now.</param>
    public WaitlistController(IClassSessionRepository repository, TimeProvider clock)
    {
        _repository = repository;
        _clock = clock;
    }

    /// <summary>Puts the member at the end of the waitlist of a full class session.</summary>
    /// <param name="id">The class session.</param>
    /// <param name="request">The member who wants to wait for a seat.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <response code="409">A seat is free, the waitlist has closed, the class session is cancelled, or the member already has a place.</response>
    [HttpPost("{id:guid}/waitlist")]
    [Authorize(Policy = FitLifePolicies.Medlem)]
    [Consumes("application/json")]
    [ProducesResponseType<WaitlistEntryResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<ActionResult<WaitlistEntryResponse>> PostWaitlistEntry(Guid id, WaitlistEntryRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ClassSession? classSession = await _repository.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        if (classSession is null)
        {
            return ClassSessionNotFound(id);
        }

        WaitlistResult result = classSession.JoinWaitlist(request.MemberId, _clock);
        switch (result)
        {
            case WaitlistResult.Joined:
                break;
            case WaitlistResult.ClassSessionNotFull:
                return Problem(statusCode: StatusCodes.Status409Conflict, title: "A seat is free. Reserve it instead.");
            case WaitlistResult.WaitlistClosed:
                return Problem(statusCode: StatusCodes.Status409Conflict, title: "The waitlist closed 2 hours before start.");
            case WaitlistResult.MemberAlreadyHasReservation:
                return Problem(statusCode: StatusCodes.Status409Conflict, title: "The member already has a seat on this class session.");
            case WaitlistResult.MemberAlreadyOnWaitlist:
                return Problem(statusCode: StatusCodes.Status409Conflict, title: "The member is already on the waitlist of this class session.");
            case WaitlistResult.ClassSessionCancelled:
                return Problem(statusCode: StatusCodes.Status409Conflict, title: ClassSessionCancelledTitle);
            default:
                throw new UnreachableException($"WaitlistResult.{result} has no status code.");
        }

        await _repository.SaveAsync(classSession, cancellationToken).ConfigureAwait(false);
        return StatusCode(StatusCodes.Status201Created, new WaitlistEntryResponse(id, request.MemberId));
    }

    private ObjectResult ClassSessionNotFound(Guid id)
    {
        return Problem(statusCode: StatusCodes.Status404NotFound, title: "No such class session.", detail: $"There is no class session {id}.");
    }
}
