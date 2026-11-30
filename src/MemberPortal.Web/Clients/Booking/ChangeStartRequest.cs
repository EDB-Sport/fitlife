namespace MemberPortal.Web.Clients.Booking;

/// <summary>The body of <c>PUT class-sessions/{id}/start</c> (#241): Booking's <c>ChangeStartRequest</c> (contracts/openapi/bookingservice.json).</summary>
/// <param name="StartsAt">The class session's new start time; after now.</param>
public sealed record ChangeStartRequest(DateTimeOffset StartsAt);
