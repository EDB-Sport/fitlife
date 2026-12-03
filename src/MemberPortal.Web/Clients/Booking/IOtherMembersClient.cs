namespace MemberPortal.Web.Clients.Booking;

/// <summary>Who else is on a class session (#1145). Apart from <see cref="IBookingClient"/>, because only <c>/mine-bookinger</c> reads it.</summary>
public interface IOtherMembersClient
{
    /// <summary>The other members with a reservation, with <c>GET api/booking/class-sessions/{id}/reservations/others</c>.</summary>
    /// <param name="classSessionId">The class session, which the logged-in member has a reservation on.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>The member ids, without the logged-in member's own.</returns>
    /// <exception cref="BookingUnavailableException">Booking answered an error, an answer that can't be read, or nothing.</exception>
    Task<IReadOnlyList<Guid>> GetOtherMembersAsync(Guid classSessionId, CancellationToken cancellationToken);
}
