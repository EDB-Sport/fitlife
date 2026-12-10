namespace McpServer.Booking;

/// <summary>Booking's answer to reserving a seat (#705): the member's new seat on the class session.</summary>
/// <param name="ClassSessionId">The class session.</param>
/// <param name="MemberId">The member who has the seat, as Booking knows them.</param>
public sealed record Reservation(Guid ClassSessionId, Guid MemberId);
