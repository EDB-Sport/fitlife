namespace MemberPortal.Web.Clients.Booking;

/// <summary>A Træner's own class sessions in Booking (#1143). Apart from <see cref="IBookingClient"/>, because only the Træner's page reads them.</summary>
public interface IMyClassSessionsClient
{
    /// <summary>The upcoming class sessions the logged-in Træner leads, by start, with <c>GET api/booking/class-sessions/mine</c>.</summary>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>The class sessions, without the cancelled ones.</returns>
    /// <exception cref="BookingUnavailableException">Booking answered an error, an answer that can't be read, or nothing.</exception>
    Task<IReadOnlyList<MyClassSessionResponse>> GetMyClassSessionsAsync(CancellationToken cancellationToken);
}
