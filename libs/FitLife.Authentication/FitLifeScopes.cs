namespace FitLife.Authentication;

/// <summary>
/// The scopes of the <see cref="FitLifeJwt.ScopeClaim"/> claim (#977): what a token's holder may do through an MCP tool. Identity
/// gives them to a Medlem's token, and the MCP server checks them before it calls Booking.
/// </summary>
public static class FitLifeScopes
{
    /// <summary>Read the member's own reservations and waitlist entries.</summary>
    public const string ReadReservations = "reservations:read";

    /// <summary>Change them: reserve, cancel, join and leave a waitlist.</summary>
    public const string WriteReservations = "reservations:write";
}
