namespace MembershipService.Api;

/// <summary>One member's name, in <c>GET /members/names</c>.</summary>
/// <param name="MemberId">The member id.</param>
/// <param name="Name">The name the member gave when joining.</param>
public sealed record MemberNameResponse(Guid MemberId, string Name);
