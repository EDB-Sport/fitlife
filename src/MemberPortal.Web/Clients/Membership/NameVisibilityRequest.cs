namespace MemberPortal.Web.Clients.Membership;

/// <summary>Membership's <c>NameVisibilityRequest</c> (contracts/openapi/membershipservice.json).</summary>
/// <param name="Visible">Whether other members on the same class session see the first name.</param>
public sealed record NameVisibilityRequest(bool Visible);
