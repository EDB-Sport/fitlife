namespace MembershipService.Api;

/// <summary>The body of <c>POST /members</c>: <c>{ "name": "Anna Holm" }</c>. Both the body and the name may be left out.</summary>
/// <param name="Name">The person's name. Over 100 characters is a 400.</param>
public sealed record JoinRequest(string? Name = null);
