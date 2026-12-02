namespace MemberPortal.Web.Clients.Membership;

/// <summary>One member's name, in Membership's answer to <c>GET members/names</c> (#1024).</summary>
/// <param name="MemberId">The member.</param>
/// <param name="Name">The name.</param>
public sealed record MemberNameResponse(Guid MemberId, string Name);
