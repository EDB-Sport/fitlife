namespace IdentityService.Application;

/// <summary>
/// The account in the token gives itself the role Medlem once it has joined Membership (#1101): an Admin or a Træner who joins
/// becomes a member and keeps the staff role.
/// </summary>
/// <param name="AccountId">The account id from the token (<c>sub</c>).</param>
/// <param name="BearerToken">The caller's token, without the <c>Bearer</c> prefix, passed on to Membership unchanged.</param>
public sealed record GiveMedlemCommand(Guid AccountId, string BearerToken);
