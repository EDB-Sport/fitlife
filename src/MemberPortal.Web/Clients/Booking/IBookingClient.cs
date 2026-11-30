namespace MemberPortal.Web.Clients.Booking;

/// <summary>Booking, reached through the gateway.</summary>
public interface IBookingClient
{
    /// <summary>The upcoming class sessions of every centre, by start, with <c>GET api/booking/class-sessions</c>. No log-in needed.</summary>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>The class sessions, in Booking's order.</returns>
    /// <exception cref="BookingUnavailableException">Booking answered an error, a body that isn't a list, or nothing.</exception>
    Task<IReadOnlyList<ClassSessionResponse>> GetClassSessionsAsync(CancellationToken cancellationToken);

    /// <summary>Reserves a seat for the logged-in member with <c>POST api/booking/class-sessions/{id}/reservations</c> (#207).</summary>
    /// <param name="classSessionId">The class session.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>Accepted, or rejected with Booking's <c>code</c>.</returns>
    /// <exception cref="BookingUnavailableException">Booking answered something else, or nothing.</exception>
    Task<BookingAnswer> ReserveAsync(Guid classSessionId, CancellationToken cancellationToken);

    /// <summary>Puts the logged-in member on the waitlist with <c>POST api/booking/class-sessions/{id}/waitlist</c> (#207).</summary>
    /// <param name="classSessionId">The class session.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>Accepted with the position, or rejected with Booking's <c>code</c>.</returns>
    /// <exception cref="BookingUnavailableException">Booking answered something else, or nothing.</exception>
    Task<BookingAnswer> JoinWaitlistAsync(Guid classSessionId, CancellationToken cancellationToken);

    /// <summary>Schedules a class session with <c>POST api/booking/class-sessions</c> (#238, #739). Træner or Admin only.</summary>
    /// <param name="request">Where, what, with whom, when, how long and how many seats.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>Accepted on 201; rejected on 400 or 404, which carry no <c>code</c>.</returns>
    /// <exception cref="BookingUnavailableException">Booking answered something else, or nothing.</exception>
    Task<BookingAnswer> ScheduleClassSessionAsync(ScheduleClassSessionRequest request, CancellationToken cancellationToken);

    /// <summary>Moves a class session to a new start with <c>PUT api/booking/class-sessions/{id}/start</c> (#241, #739). Træner or Admin only.</summary>
    /// <param name="classSessionId">The class session.</param>
    /// <param name="startsAt">The new start time.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>Accepted on 204; rejected on 404 or 409 with Booking's <c>code</c>.</returns>
    /// <exception cref="BookingUnavailableException">Booking answered something else, or nothing.</exception>
    Task<BookingAnswer> ChangeStartAsync(Guid classSessionId, DateTimeOffset startsAt, CancellationToken cancellationToken);

    /// <summary>Cancels a class session with <c>POST api/booking/class-sessions/{id}/cancellation</c> (#239, #739). Træner or Admin only.</summary>
    /// <param name="classSessionId">The class session.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>Accepted on 204; rejected on 404 or 409 with Booking's <c>code</c>.</returns>
    /// <exception cref="BookingUnavailableException">Booking answered something else, or nothing.</exception>
    Task<BookingAnswer> CancelClassSessionAsync(Guid classSessionId, CancellationToken cancellationToken);

    /// <summary>The logged-in member's upcoming reservations and waitlist entries, with <c>GET api/booking/reservations/mine</c> (#208).</summary>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>Both lists, by start.</returns>
    /// <exception cref="BookingForbiddenException">Booking answered 403: the account has no role Medlem.</exception>
    /// <exception cref="BookingUnavailableException">Booking answered another error, a body that can't be read, or nothing.</exception>
    Task<MyReservationsResponse> GetMyReservationsAsync(CancellationToken cancellationToken);

    /// <summary>Cancels the logged-in member's reservation with <c>DELETE api/booking/class-sessions/{id}/reservations/mine</c> (#208).</summary>
    /// <param name="classSessionId">The class session.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>Accepted on 204; rejected with <see cref="BookingAnswer.NotFoundCode"/> on 404, or with Booking's <c>code</c>.</returns>
    /// <exception cref="BookingUnavailableException">Booking answered something else, or nothing.</exception>
    Task<BookingAnswer> CancelReservationAsync(Guid classSessionId, CancellationToken cancellationToken);

    /// <summary>Takes the logged-in member off the waitlist with <c>DELETE api/booking/class-sessions/{id}/waitlist/mine</c> (#208).</summary>
    /// <param name="classSessionId">The class session.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>Accepted on 204; rejected with <see cref="BookingAnswer.NotFoundCode"/> on 404, or with Booking's <c>code</c>.</returns>
    /// <exception cref="BookingUnavailableException">Booking answered something else, or nothing.</exception>
    Task<BookingAnswer> LeaveWaitlistAsync(Guid classSessionId, CancellationToken cancellationToken);
}
