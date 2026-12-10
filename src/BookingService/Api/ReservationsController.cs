using System.Diagnostics;
using BookingService.Application;
using BookingService.Domain;
using FitLife.Authentication;
using FitLife.OpenApi;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace BookingService.Api;

/// <summary>
/// Reservations over HTTP (#171): reserving a seat (#260), cancelling your own (#262) and who else has one (#1145). The rules live in
/// <see cref="ClassSession"/>; this class only calls the handlers and turns their answer into a status code. The class
/// schedule is <see cref="ClassScheduleController"/> and the waitlist <see cref="WaitlistController"/>.
/// </summary>
[ApiController]
[Route("class-sessions")]
[Tags("ClassSessions")]
public sealed class ReservationsController : ControllerBase
{
    private const string NoReservationTitle = "You have no seat on this class session.";

    /// <summary>Reserves a seat for the member behind the token (#260). Membership says who the member is and whether they may book.</summary>
    /// <param name="id">The class session.</param>
    /// <param name="reserveSeat">Asks Membership, then the class session.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <response code="403">The token has no role Medlem, or the account has no active membership (code MembershipNotActive).</response>
    /// <response code="409">The class session rejected the reservation; code is the reason, e.g. ClassSessionFull or TooFarAhead.</response>
    /// <response code="503">Membership didn't answer (code MembershipUnavailable).</response>
    [HttpPost("{id:guid}/reservations")]
    [Authorize(Policy = FitLifePolicies.Medlem)]
    [ProblemCodes(StatusCodes.Status403Forbidden, nameof(ReserveSeatOutcome.MembershipNotActive))]
    [ProblemCodes(StatusCodes.Status404NotFound, nameof(ReserveSeatOutcome.ClassSessionNotFound))]
    [ProblemCodes(
        StatusCodes.Status409Conflict,
        nameof(ReservationResult.ClassSessionFull),
        nameof(ReservationResult.MemberAlreadyHasReservation),
        nameof(ReservationResult.TooFarAhead),
        nameof(ReservationResult.ClassSessionCancelled),
        nameof(ReservationResult.ClassSessionStarted),
        nameof(ReserveSeatOutcome.ConcurrentChange))]
    [ProblemCodes(StatusCodes.Status503ServiceUnavailable, nameof(ReserveSeatOutcome.MembershipUnavailable))]
    [ProducesResponseType<ReservationResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<ActionResult<ReservationResponse>> PostReservation(Guid id, [FromServices] ReserveSeatCommandHandler reserveSeat, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reserveSeat);
        if (!Guid.TryParse(User.GetAccountId(), out Guid accountId))
        {
            return ReservationProblems.Create(this, StatusCodes.Status403Forbidden, "The token's account id is not an account.", nameof(ReserveSeatOutcome.MembershipNotActive));
        }

        string bearerToken = Request.Headers.Authorization.ToString()["Bearer ".Length..];
        ReserveSeatResult result = await reserveSeat.Handle(new ReserveSeatCommand(id, accountId, bearerToken), cancellationToken).ConfigureAwait(false);
        switch (result.Outcome)
        {
            case ReserveSeatOutcome.Answered when result.Reservation == ReservationResult.Made:
                return StatusCode(StatusCodes.Status201Created, new ReservationResponse(id, result.MemberId));
            case ReserveSeatOutcome.Answered:
                return ReservationProblems.Rejected(this, result.Reservation);
            case ReserveSeatOutcome.MembershipNotActive:
                return ReservationProblems.Create(this, StatusCodes.Status403Forbidden, "Only an active membership gives the right to book.", result.Outcome.ToString());
            case ReserveSeatOutcome.MembershipUnavailable:
                return ReservationProblems.Create(this, StatusCodes.Status503ServiceUnavailable, "Membership didn't answer. Try again.", result.Outcome.ToString());
            case ReserveSeatOutcome.ClassSessionNotFound:
                return ReservationProblems.Create(this, StatusCodes.Status404NotFound, "No such class session.", result.Outcome.ToString());
            case ReserveSeatOutcome.ConcurrentChange:
                return ReservationProblems.Create(this, StatusCodes.Status409Conflict, ConcurrentChangeExceptionHandler.Title, result.Outcome.ToString());
            default:
                throw new UnreachableException($"ReserveSeatOutcome.{result.Outcome} has no status code.");
        }
    }

    /// <summary>
    /// Cancels the reservation of the member behind the token (#262). The route has no member id, so nobody can cancel another
    /// member's reservation. When someone is on the waitlist, the first waitlist entry gets the seat.
    /// </summary>
    /// <param name="id">The class session.</param>
    /// <param name="cancelReservation">Asks Membership, then the class session, and publishes ReservationMade for a seat from the waitlist (#192).</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <response code="404">No such class session (code ClassSessionNotFound), or the member has no seat on it (code NoReservation).</response>
    /// <response code="409">The class session has started (code ClassSessionStarted), or another request changed it at the same time (code ConcurrentChange).</response>
    /// <response code="503">Membership didn't answer (code MembershipUnavailable).</response>
    [HttpDelete("{id:guid}/reservations/mine")]
    [Authorize(Policy = FitLifePolicies.Medlem)]
    [ProblemCodes(StatusCodes.Status404NotFound, nameof(CancelReservationOutcome.NoReservation), nameof(CancelReservationOutcome.ClassSessionNotFound))]
    [ProblemCodes(StatusCodes.Status409Conflict, nameof(CancelReservationOutcome.ClassSessionStarted), nameof(ReserveSeatOutcome.ConcurrentChange))]
    [ProblemCodes(StatusCodes.Status503ServiceUnavailable, nameof(CancelReservationOutcome.MembershipUnavailable))]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<Results<NoContent, ProblemHttpResult>> DeleteMyReservation(Guid id, [FromServices] CancelReservationCommandHandler cancelReservation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cancelReservation);
        if (!Guid.TryParse(User.GetAccountId(), out Guid accountId))
        {
            return CodedProblem(StatusCodes.Status404NotFound, NoReservationTitle, nameof(CancelReservationOutcome.NoReservation));
        }

        string bearerToken = Request.Headers.Authorization.ToString()["Bearer ".Length..];
        CancelReservationOutcome outcome = await cancelReservation.Handle(new CancelReservationCommand(id, accountId, bearerToken), cancellationToken).ConfigureAwait(false);
        switch (outcome)
        {
            case CancelReservationOutcome.Cancelled:
                return TypedResults.NoContent();
            case CancelReservationOutcome.NoReservation:
                return CodedProblem(StatusCodes.Status404NotFound, NoReservationTitle, outcome.ToString());
            case CancelReservationOutcome.ClassSessionNotFound:
                return CodedProblem(StatusCodes.Status404NotFound, "No such class session.", outcome.ToString());
            case CancelReservationOutcome.ClassSessionStarted:
                return CodedProblem(StatusCodes.Status409Conflict, "The class session has started.", outcome.ToString());
            case CancelReservationOutcome.MembershipUnavailable:
                return CodedProblem(StatusCodes.Status503ServiceUnavailable, "Membership didn't answer. Try again.", outcome.ToString());
            default:
                throw new UnreachableException($"CancelReservationOutcome.{outcome} has no status code.");
        }
    }

    /// <summary>
    /// Who else has a reservation on a class session, for a member who has one themself (#1145). Ids only, without the waitlist:
    /// Membership knows the first names, and gives only those of the members who chose to show them.
    /// </summary>
    /// <param name="id">The class session.</param>
    /// <param name="getOtherMembers">Asks Membership, then reads the class session.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <response code="403">The token has no role Medlem, or the member has no seat on the class session (code NoReservation).</response>
    /// <response code="404">No such class session (code ClassSessionNotFound).</response>
    /// <response code="503">Membership didn't answer (code MembershipUnavailable).</response>
    [HttpGet("{id:guid}/reservations/others")]
    [Authorize(Policy = FitLifePolicies.Medlem)]
    [ProblemCodes(StatusCodes.Status403Forbidden, nameof(GetOtherMembersOutcome.NoReservation))]
    [ProblemCodes(StatusCodes.Status404NotFound, nameof(GetOtherMembersOutcome.ClassSessionNotFound))]
    [ProblemCodes(StatusCodes.Status503ServiceUnavailable, nameof(GetOtherMembersOutcome.MembershipUnavailable))]
    [ProducesResponseType<OtherMembersResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<Results<Ok<OtherMembersResponse>, ProblemHttpResult>> GetOtherMembers(Guid id, [FromServices] GetOtherMembersQueryHandler getOtherMembers, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(getOtherMembers);
        if (!Guid.TryParse(User.GetAccountId(), out Guid accountId))
        {
            return CodedProblem(StatusCodes.Status403Forbidden, NoReservationTitle, nameof(GetOtherMembersOutcome.NoReservation));
        }

        string bearerToken = Request.Headers.Authorization.ToString()["Bearer ".Length..];
        GetOtherMembersResult result = await getOtherMembers.Handle(new GetOtherMembersQuery(id, accountId, bearerToken), cancellationToken).ConfigureAwait(false);
        switch (result.Outcome)
        {
            case GetOtherMembersOutcome.Found:
                return TypedResults.Ok(new OtherMembersResponse(result.MemberIds));
            case GetOtherMembersOutcome.NoReservation:
                return CodedProblem(StatusCodes.Status403Forbidden, NoReservationTitle, result.Outcome.ToString());
            case GetOtherMembersOutcome.ClassSessionNotFound:
                return CodedProblem(StatusCodes.Status404NotFound, "No such class session.", result.Outcome.ToString());
            case GetOtherMembersOutcome.MembershipUnavailable:
                return CodedProblem(StatusCodes.Status503ServiceUnavailable, "Membership didn't answer. Try again.", result.Outcome.ToString());
            default:
                throw new UnreachableException($"GetOtherMembersOutcome.{result.Outcome} has no status code.");
        }
    }

    private static ProblemHttpResult CodedProblem(int status, string title, string code)
    {
        return TypedResults.Problem(statusCode: status, title: title, extensions: new Dictionary<string, object?>(StringComparer.Ordinal) { [ReservationProblems.CodeExtension] = code });
    }
}
