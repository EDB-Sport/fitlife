namespace IdentityService.Application;

/// <summary>Staff ask for accounts (Konto): an Admin to pick the one to make a Træner, a Træner to pick a member (#894). No paging: the PoC has a handful of accounts.</summary>
/// <param name="MembersOnly">Only the accounts with the role <see cref="Domain.Role.Medlem"/>.</param>
public sealed record GetAccountsQuery(bool MembersOnly = false);
