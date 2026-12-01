namespace McpServer.Booking;

/// <summary>
/// Asks Booking through the gateway (CONTEXT-MAP section 4): the class schedule, and the member's own calls with the member's token
/// (#704). The data and the rules are Booking's: this only passes them on.
/// </summary>
public interface IBookingClient
{
    /// <summary>Asks for the upcoming class sessions of a centre, or of every centre, in the order Booking answers them.</summary>
    /// <param name="centerId">The centre; <see langword="null"/> for every centre.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The class sessions Booking answers, none changed.</returns>
    /// <exception cref="BookingUnavailableException">Booking answered an error, an answer that can't be read, or didn't answer at all.</exception>
    Task<IReadOnlyList<ClassSession>> GetClassSessionsAsync(Guid? centerId, CancellationToken cancellationToken);

    /// <summary>The member's upcoming reservations and waitlist entries, with <c>GET /reservations/mine</c> (#265, #704).</summary>
    /// <param name="authorization">The caller's <c>Authorization</c> header, sent on unchanged; <see langword="null"/> sends none.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Ok with both lists, or a rejection (401, 403) with its status and <c>code</c>.</returns>
    /// <exception cref="BookingUnavailableException">Booking answered a server error, an answer that can't be read, or didn't answer at all.</exception>
    Task<BookingAnswer<MyReservations>> GetMyReservationsAsync(string? authorization, CancellationToken cancellationToken);
}
