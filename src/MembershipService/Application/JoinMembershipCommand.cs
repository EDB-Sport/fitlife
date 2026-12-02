namespace MembershipService.Application;

/// <summary>A person with an account joins FitLife (UC5).</summary>
/// <param name="AccountId">The account id from the token.</param>
/// <param name="Name">The person's name, or null when none was given.</param>
public sealed record JoinMembershipCommand(string AccountId, string? Name = null);
