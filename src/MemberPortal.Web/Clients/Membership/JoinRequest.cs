namespace MemberPortal.Web.Clients.Membership;

/// <summary>The body of Membership's <c>POST members</c>.</summary>
/// <param name="Name">The person's name, or null.</param>
public sealed record JoinRequest(string? Name);
