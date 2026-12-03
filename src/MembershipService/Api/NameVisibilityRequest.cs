namespace MembershipService.Api;

/// <summary>The body of <c>PUT /members/me/name-visibility</c> (#1145).</summary>
/// <param name="Visible">True to show the first name to other members on the same class session, false to hide it. Must be given.</param>
public sealed record NameVisibilityRequest(bool? Visible);
