namespace MemberPortal.Web.Clients.Booking;

/// <summary>The body of <c>PUT class-sessions/{id}/capacity</c> (#1029): Booking's <c>ChangeCapacityRequest</c> (contracts/openapi/bookingservice.json).</summary>
/// <param name="Capacity">How many members can have a reservation from now on.</param>
public sealed record ChangeCapacityRequest(int Capacity);
