namespace MemberPortal.Web.Clients.Booking;

/// <summary>Booking, reached through the gateway.</summary>
public interface IBookingClient
{
    /// <summary>The upcoming class sessions of a window of days, by start, with <c>GET api/booking/class-sessions</c>. No log-in needed.</summary>
    /// <param name="from">The window's first day; <see langword="null"/> leaves it to Booking, which answers today.</param>
    /// <param name="until">The window's last day; <see langword="null"/> leaves it to Booking, which answers 27 days after the first.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>The class sessions, in Booking's order.</returns>
    /// <exception cref="BookingUnavailableException">Booking answered an error, a body that isn't a list, or nothing.</exception>
    Task<IReadOnlyList<ClassSessionResponse>> GetClassSessionsAsync(DateOnly? from, DateOnly? until, CancellationToken cancellationToken);

    /// <summary>Reserves a seat for the logged-in member with <c>POST api/booking/class-sessions/{id}/reservations</c> (#207).</summary>
    /// <param name="classSessionId">The class session.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>Ok, or a problem with Booking's status and <c>code</c> (a 404 without one is <c>ClassSessionNotFound</c>).</returns>
    /// <exception cref="BookingUnavailableException">Booking answered something else, or nothing.</exception>
    Task<ClientResult<int?>> ReserveAsync(Guid classSessionId, CancellationToken cancellationToken);

    /// <summary>Puts the logged-in member on the waitlist with <c>POST api/booking/class-sessions/{id}/waitlist</c> (#207).</summary>
    /// <param name="classSessionId">The class session.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>Ok with the position, or a problem with Booking's status and <c>code</c> (a 404 without one is <c>ClassSessionNotFound</c>).</returns>
    /// <exception cref="BookingUnavailableException">Booking answered something else, or nothing.</exception>
    Task<ClientResult<int?>> JoinWaitlistAsync(Guid classSessionId, CancellationToken cancellationToken);

    /// <summary>Schedules a class session with <c>POST api/booking/class-sessions</c> (#238, #739). Træner or Admin only.</summary>
    /// <param name="request">Where, what, with whom, when, how long and how many seats.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>Ok on 201; a problem on 400 or 404, which carry no <c>code</c>.</returns>
    /// <exception cref="BookingUnavailableException">Booking answered something else, or nothing.</exception>
    Task<ClientResult<int?>> ScheduleClassSessionAsync(ScheduleClassSessionRequest request, CancellationToken cancellationToken);

    /// <summary>Moves a class session to a new start with <c>PUT api/booking/class-sessions/{id}/start</c> (#241, #739). Træner or Admin only.</summary>
    /// <param name="classSessionId">The class session.</param>
    /// <param name="startsAt">The new start time.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>Ok on 204; a problem on 404 or 409 with Booking's <c>code</c>.</returns>
    /// <exception cref="BookingUnavailableException">Booking answered something else, or nothing.</exception>
    Task<ClientResult<int?>> ChangeStartAsync(Guid classSessionId, DateTimeOffset startsAt, CancellationToken cancellationToken);

    /// <summary>Changes a class session's capacity with <c>PUT api/booking/class-sessions/{id}/capacity</c> (#1029). Træner or Admin only.</summary>
    /// <param name="classSessionId">The class session.</param>
    /// <param name="capacity">How many members can have a reservation from now on.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>Ok on 204; a problem on 404 or 409 with Booking's <c>code</c>.</returns>
    /// <exception cref="BookingUnavailableException">Booking answered something else, or nothing.</exception>
    Task<ClientResult<int?>> ChangeCapacityAsync(Guid classSessionId, int capacity, CancellationToken cancellationToken);

    /// <summary>Cancels a class session with <c>POST api/booking/class-sessions/{id}/cancellation</c> (#239, #739). Træner or Admin only.</summary>
    /// <param name="classSessionId">The class session.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>Ok on 204; a problem on 404 or 409 with Booking's <c>code</c>.</returns>
    /// <exception cref="BookingUnavailableException">Booking answered something else, or nothing.</exception>
    Task<ClientResult<int?>> CancelClassSessionAsync(Guid classSessionId, CancellationToken cancellationToken);

    /// <summary>Who is on a class session, with <c>GET api/booking/class-sessions/{id}/participants</c> (#1024). Træner or Admin only.</summary>
    /// <param name="classSessionId">The class session.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>The members with a reservation, and the waitlist.</returns>
    /// <exception cref="BookingUnavailableException">Booking answered an error, a body that can't be read, or nothing.</exception>
    Task<ParticipantsResponse> GetParticipantsAsync(Guid classSessionId, CancellationToken cancellationToken);

    /// <summary>The logged-in member's upcoming reservations and waitlist entries, with <c>GET api/booking/reservations/mine</c> (#208).</summary>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>Both lists, by start.</returns>
    /// <exception cref="BookingForbiddenException">Booking answered 403: the account has no role Medlem.</exception>
    /// <exception cref="BookingUnavailableException">Booking answered another error, a body that can't be read, or nothing.</exception>
    Task<MyReservationsResponse> GetMyReservationsAsync(CancellationToken cancellationToken);

    /// <summary>Cancels the logged-in member's reservation with <c>DELETE api/booking/class-sessions/{id}/reservations/mine</c> (#208).</summary>
    /// <param name="classSessionId">The class session.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>Ok on 204, or a problem with Booking's status and <c>code</c>: a 404 means there was nothing to remove.</returns>
    /// <exception cref="BookingUnavailableException">Booking answered something else, or nothing.</exception>
    Task<ClientResult<int?>> CancelReservationAsync(Guid classSessionId, CancellationToken cancellationToken);

    /// <summary>Takes the logged-in member off the waitlist with <c>DELETE api/booking/class-sessions/{id}/waitlist/mine</c> (#208).</summary>
    /// <param name="classSessionId">The class session.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>Ok on 204, or a problem with Booking's status and <c>code</c>: a 404 means there was nothing to remove.</returns>
    /// <exception cref="BookingUnavailableException">Booking answered something else, or nothing.</exception>
    Task<ClientResult<int?>> LeaveWaitlistAsync(Guid classSessionId, CancellationToken cancellationToken);
}
