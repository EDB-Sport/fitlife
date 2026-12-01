using BookingService.Application;
using FitLife.Authentication;
using FitLife.OpenApi;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BookingService.Api;

/// <summary>
/// The member's own reservations and waitlist entries over HTTP (#265). The route has no member id, so nobody can read
/// another member's list. This class only calls <see cref="GetMyReservationsQueryHandler"/> and turns its answer into a status code.
/// </summary>
[ApiController]
[Route("reservations")]
[Tags("ClassSessions")]
public sealed class MyReservationsController : ControllerBase
{
    /// <summary>
    /// Lists the upcoming reservations and waitlist entries of the member behind the token (#265), each by start, with the
    /// position on each waitlist. An account that is not a member gets two empty lists.
    /// </summary>
    /// <param name="getMyReservations">Asks Membership, then reads the class sessions.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <response code="503">Membership didn't answer (code MembershipUnavailable).</response>
    [HttpGet("mine")]
    [Authorize(Policy = FitLifePolicies.Medlem)]
    [ProblemCodes(StatusCodes.Status503ServiceUnavailable, nameof(MyReservations.MembershipUnavailable))]
    [ProducesResponseType<MyReservationsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<ActionResult<MyReservationsResponse>> GetMyReservations([FromServices] GetMyReservationsQueryHandler getMyReservations, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(getMyReservations);
        if (!Guid.TryParse(User.GetAccountId(), out Guid accountId))
        {
            // A token without an account id belongs to no member
            return Ok(new MyReservationsResponse([], []));
        }

        string bearerToken = Request.Headers.Authorization.ToString()["Bearer ".Length..];
        MyReservations answer = await getMyReservations.Handle(new GetMyReservationsQuery(accountId, bearerToken), cancellationToken).ConfigureAwait(false);
        if (answer.IsMembershipUnavailable)
        {
            return ReservationProblems.Create(this, StatusCodes.Status503ServiceUnavailable, "Membership didn't answer. Try again.", nameof(MyReservations.MembershipUnavailable));
        }

        return Ok(new MyReservationsResponse(
            [.. answer.Reservations.Select(reservation => new MyReservationResponse(reservation.ClassSessionId, reservation.ClassTypeName, reservation.CenterName, reservation.StartsAt))],
            [.. answer.WaitlistEntries.Select(entry => new MyWaitlistEntryResponse(entry.ClassSessionId, entry.ClassTypeName, entry.CenterName, entry.StartsAt, entry.Position))]));
    }
}
