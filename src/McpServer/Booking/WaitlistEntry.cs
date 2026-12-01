namespace McpServer.Booking;

/// <summary>Booking's answer to joining the waitlist (#705): the member's new waitlist entry.</summary>
/// <param name="Position">The entry's place on the waitlist, 1 for the first.</param>
public sealed record WaitlistEntry(int Position);
