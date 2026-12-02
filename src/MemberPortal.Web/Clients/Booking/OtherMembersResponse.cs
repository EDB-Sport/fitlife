namespace MemberPortal.Web.Clients.Booking;

/// <summary>Booking's <c>OtherMembersResponse</c> (contracts/openapi/bookingservice.json).</summary>
/// <param name="MemberIds">The member ids.</param>
public sealed record OtherMembersResponse(IReadOnlyList<Guid>? MemberIds);
