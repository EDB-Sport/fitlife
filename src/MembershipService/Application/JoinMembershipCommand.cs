namespace MembershipService.Application;

/// <summary>A person with an account joins FitLife (UC5).</summary>
/// <param name="AccountId">The account id from the token.</param>
/// <param name="Name">The person's name, or null when none was given.</param>
/// <param name="IsStaff">The token holds Træner or Admin: the account gets a free Personalemedlemskab (#1140).</param>
public sealed record JoinMembershipCommand(string AccountId, string? Name = null, bool IsStaff = false);
