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
}
