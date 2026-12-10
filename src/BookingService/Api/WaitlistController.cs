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
/// The waitlist over HTTP (#171). The rules live in <see cref="ClassSession"/>; this class only calls the handler and turns its
/// answer into a status code, with the codes <see cref="ReservationsController"/> uses (#260). The class schedule is
/// <see cref="ClassScheduleController"/>.
/// </summary>
[ApiController]
[Route("class-sessions")]
[Tags("ClassSessions")]
public sealed class WaitlistController : ControllerBase
{
    private const string NoWaitlistEntryTitle = "You have no waitlist entry on this class session.";

    /// <summary>
    /// Puts the member behind the token at the end of the waitlist of a full class session (#263). Membership says who the member
    /// is and whether they may book: a waitlist entry turns into a reservation by itself.
    /// </summary>
    /// <param name="id">The class session.</param>
    /// <param name="joinWaitlist">Asks Membership, then the class session.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <response code="201">The member is on the waitlist; position is the entry's place, 1 for the first.</response>
    /// <response code="403">The token has no role Medlem, or the account has no active membership (code MembershipNotActive).</response>
    /// <response code="404">No such class session (code ClassSessionNotFound).</response>
    /// <response code="409">The class session rejected the waitlist entry; code is the reason, e.g. ClassSessionNotFull, WaitlistClosed or NoWaitlist (personal training).</response>
    /// <response code="503">Membership didn't answer (code MembershipUnavailable).</response>
    [HttpPost("{id:guid}/waitlist")]
    [Authorize(Policy = FitLifePolicies.Medlem)]
    [ProblemCodes(StatusCodes.Status403Forbidden, nameof(JoinWaitlistOutcome.MembershipNotActive))]
    [ProblemCodes(StatusCodes.Status404NotFound, nameof(JoinWaitlistOutcome.ClassSessionNotFound))]
    [ProblemCodes(
        StatusCodes.Status409Conflict,
        nameof(WaitlistResult.ClassSessionCancelled),
        nameof(WaitlistResult.ClassSessionNotFull),
        nameof(WaitlistResult.MemberAlreadyHasReservation),
        nameof(WaitlistResult.MemberAlreadyOnWaitlist),
        nameof(WaitlistResult.NoWaitlist),
        nameof(WaitlistResult.WaitlistClosed),
        nameof(ReserveSeatOutcome.ConcurrentChange))]
    [ProblemCodes(StatusCodes.Status503ServiceUnavailable, nameof(JoinWaitlistOutcome.MembershipUnavailable))]
    [ProducesResponseType<WaitlistEntryResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<ActionResult<WaitlistEntryResponse>> PostWaitlistEntry(Guid id, [FromServices] JoinWaitlistCommandHandler joinWaitlist, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(joinWaitlist);
        if (!Guid.TryParse(User.GetAccountId(), out Guid accountId))
        {
            return ReservationProblems.Create(this, StatusCodes.Status403Forbidden, "The token's account id is not an account.", nameof(JoinWaitlistOutcome.MembershipNotActive));
        }

        string bearerToken = Request.Headers.Authorization.ToString()["Bearer ".Length..];
        JoinWaitlistResult result = await joinWaitlist.Handle(new JoinWaitlistCommand(id, accountId, bearerToken), cancellationToken).ConfigureAwait(false);
        switch (result.Outcome)
        {
            case JoinWaitlistOutcome.Answered when result.Waitlist == WaitlistResult.Joined:
                return StatusCode(StatusCodes.Status201Created, new WaitlistEntryResponse(result.Position));
            case JoinWaitlistOutcome.Answered:
                return ReservationProblems.Create(this, StatusCodes.Status409Conflict, TitleOf(result.Waitlist), result.Waitlist.ToString());
            case JoinWaitlistOutcome.MembershipNotActive:
                return ReservationProblems.Create(this, StatusCodes.Status403Forbidden, "Only an active membership gives the right to book.", result.Outcome.ToString());
            case JoinWaitlistOutcome.MembershipUnavailable:
                return ReservationProblems.Create(this, StatusCodes.Status503ServiceUnavailable, "Membership didn't answer. Try again.", result.Outcome.ToString());
            case JoinWaitlistOutcome.ClassSessionNotFound:
                return ReservationProblems.Create(this, StatusCodes.Status404NotFound, "No such class session.", result.Outcome.ToString());
            default:
                throw new UnreachableException($"JoinWaitlistOutcome.{result.Outcome} has no status code.");
        }
    }

    /// <summary>
    /// Removes the waitlist entry of the member behind the token (#264). The route has no member id, so nobody can leave
    /// another member's entry. The entries behind it keep their order; no reservation is touched.
    /// </summary>
    /// <param name="id">The class session.</param>
    /// <param name="leaveWaitlist">Asks Membership, then the class session.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <response code="404">No such class session (code ClassSessionNotFound), the account is not a member, or the member has no waitlist entry there (code NoWaitlistEntry).</response>
    /// <response code="409">Another request changed the class session at the same time (code ConcurrentChange).</response>
    /// <response code="503">Membership didn't answer (code MembershipUnavailable).</response>
    [HttpDelete("{id:guid}/waitlist/mine")]
    [Authorize(Policy = FitLifePolicies.Medlem)]
    [ProblemCodes(StatusCodes.Status404NotFound, nameof(LeaveWaitlistOutcome.NoWaitlistEntry), nameof(LeaveWaitlistOutcome.ClassSessionNotFound))]
    [ProblemCodes(StatusCodes.Status409Conflict, nameof(ReserveSeatOutcome.ConcurrentChange))]
    [ProblemCodes(StatusCodes.Status503ServiceUnavailable, nameof(LeaveWaitlistOutcome.MembershipUnavailable))]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<Results<NoContent, ProblemHttpResult>> DeleteMyWaitlistEntry(Guid id, [FromServices] LeaveWaitlistCommandHandler leaveWaitlist, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(leaveWaitlist);
        if (!Guid.TryParse(User.GetAccountId(), out Guid accountId))
        {
            return CodedProblem(StatusCodes.Status404NotFound, NoWaitlistEntryTitle, nameof(LeaveWaitlistOutcome.NoWaitlistEntry));
        }

        string bearerToken = Request.Headers.Authorization.ToString()["Bearer ".Length..];
        LeaveWaitlistOutcome outcome = await leaveWaitlist.Handle(new LeaveWaitlistCommand(id, accountId, bearerToken), cancellationToken).ConfigureAwait(false);
        switch (outcome)
        {
            case LeaveWaitlistOutcome.Left:
                return TypedResults.NoContent();
            case LeaveWaitlistOutcome.NoWaitlistEntry:
                return CodedProblem(StatusCodes.Status404NotFound, NoWaitlistEntryTitle, outcome.ToString());
            case LeaveWaitlistOutcome.ClassSessionNotFound:
                return CodedProblem(StatusCodes.Status404NotFound, "No such class session.", outcome.ToString());
            case LeaveWaitlistOutcome.MembershipUnavailable:
                return CodedProblem(StatusCodes.Status503ServiceUnavailable, "Membership didn't answer. Try again.", outcome.ToString());
            default:
                throw new UnreachableException($"LeaveWaitlistOutcome.{outcome} has no status code.");
        }
    }

    private static ProblemHttpResult CodedProblem(int status, string title, string code)
    {
        return TypedResults.Problem(statusCode: status, title: title, extensions: new Dictionary<string, object?>(StringComparer.Ordinal) { [ReservationProblems.CodeExtension] = code });
    }

    private static string TitleOf(WaitlistResult result)
    {
        switch (result)
        {
            case WaitlistResult.ClassSessionNotFull:
                return "A seat is free. Reserve it instead.";
            case WaitlistResult.WaitlistClosed:
                return "The waitlist closed 2 hours before start.";
            case WaitlistResult.MemberAlreadyHasReservation:
                return "The member already has a seat on this class session.";
            case WaitlistResult.MemberAlreadyOnWaitlist:
                return "The member is already on the waitlist of this class session.";
            case WaitlistResult.NoWaitlist:
                return "Personal training has no waitlist.";
            case WaitlistResult.ClassSessionCancelled:
                return "The class session is cancelled.";
            default:
                throw new UnreachableException($"WaitlistResult.{result} is not a rejection with a title.");
        }
    }
}
