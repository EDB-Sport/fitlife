namespace McpServer.Booking;

/// <summary>
/// Asks Booking through the gateway (CONTEXT-MAP section 4): the class schedule, and the member's own calls with the member's token
/// (#704, #705). The data and the rules are Booking's: this only passes them on.
/// </summary>
public interface IBookingClient
{
    /// <summary>Asks for the upcoming class sessions of a window of days, of a centre and a class type, or of all of them, in the order Booking answers them.</summary>
    /// <param name="centerId">The centre; <see langword="null"/> for every centre.</param>
    /// <param name="classTypeId">The class type; <see langword="null"/> for every class type.</param>
    /// <param name="from">The window's first day; <see langword="null"/> leaves it to Booking, which answers today.</param>
    /// <param name="until">The window's last day; <see langword="null"/> leaves it to Booking, which answers 27 days after the first.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The class sessions Booking answers, none changed.</returns>
    /// <exception cref="BookingUnavailableException">Booking answered an error, an answer that can't be read, or didn't answer at all.</exception>
    Task<IReadOnlyList<ClassSession>> GetClassSessionsAsync(
        Guid? centerId, Guid? classTypeId, DateOnly? from, DateOnly? until, CancellationToken cancellationToken);

    /// <summary>
    /// One class session by its id, with <c>GET /class-sessions/{id}</c> (#1293), open as the class schedule. The confirmation step
    /// names it with this.
    /// </summary>
    /// <param name="classSessionId">The class session.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The class session, or <see langword="null"/> on a 404: Booking has no such class session.</returns>
    /// <exception cref="BookingUnavailableException">Booking answered another error, an answer that can't be read, or didn't answer at all.</exception>
    Task<ClassSession?> GetClassSessionAsync(Guid classSessionId, CancellationToken cancellationToken);

    /// <summary>The member's upcoming reservations and waitlist entries, with <c>GET /reservations/mine</c> (#265, #704).</summary>
    /// <param name="authorization">The caller's <c>Authorization</c> header, sent on unchanged; <see langword="null"/> sends none.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Ok with both lists, or a rejection (401, 403) with its status and <c>code</c>.</returns>
    /// <exception cref="BookingUnavailableException">Booking answered a server error, an answer that can't be read, or didn't answer at all.</exception>
    Task<BookingAnswer<MyReservations>> GetMyReservationsAsync(string? authorization, CancellationToken cancellationToken);

    /// <summary>Reserves a seat for the member with <c>POST /class-sessions/{id}/reservations</c> (#260, #705).</summary>
    /// <param name="classSessionId">The class session.</param>
    /// <param name="authorization">The caller's <c>Authorization</c> header, sent on unchanged; <see langword="null"/> sends none.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Ok with the reservation, or a rejection (401, 403, 404, 409) with its status and <c>code</c>.</returns>
    /// <exception cref="BookingUnavailableException">Booking answered a server error, an answer that can't be read, or didn't answer at all.</exception>
    Task<BookingAnswer<Reservation>> ReserveSeatAsync(Guid classSessionId, string? authorization, CancellationToken cancellationToken);

    /// <summary>Cancels the member's reservation with <c>DELETE /class-sessions/{id}/reservations/mine</c> (#262, #705).</summary>
    /// <param name="classSessionId">The class session.</param>
    /// <param name="authorization">The caller's <c>Authorization</c> header, sent on unchanged; <see langword="null"/> sends none.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Ok on 204, or a rejection (401, 403, 404, 409) with its status and <c>code</c>.</returns>
    /// <exception cref="BookingUnavailableException">Booking answered a server error, or didn't answer at all.</exception>
    Task<BookingAnswer<Done>> CancelReservationAsync(Guid classSessionId, string? authorization, CancellationToken cancellationToken);

    /// <summary>Puts the member on the waitlist with <c>POST /class-sessions/{id}/waitlist</c> (#263, #705).</summary>
    /// <param name="classSessionId">The class session.</param>
    /// <param name="authorization">The caller's <c>Authorization</c> header, sent on unchanged; <see langword="null"/> sends none.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Ok with the position, or a rejection (401, 403, 404, 409) with its status and <c>code</c>.</returns>
    /// <exception cref="BookingUnavailableException">Booking answered a server error, an answer that can't be read, or didn't answer at all.</exception>
    Task<BookingAnswer<WaitlistEntry>> JoinWaitlistAsync(Guid classSessionId, string? authorization, CancellationToken cancellationToken);

    /// <summary>Takes the member off the waitlist with <c>DELETE /class-sessions/{id}/waitlist/mine</c> (#264, #705).</summary>
    /// <param name="classSessionId">The class session.</param>
    /// <param name="authorization">The caller's <c>Authorization</c> header, sent on unchanged; <see langword="null"/> sends none.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Ok on 204, or a rejection (401, 403, 404) with its status and <c>code</c>.</returns>
    /// <exception cref="BookingUnavailableException">Booking answered a server error, or didn't answer at all.</exception>
    Task<BookingAnswer<Done>> LeaveWaitlistAsync(Guid classSessionId, string? authorization, CancellationToken cancellationToken);
}
