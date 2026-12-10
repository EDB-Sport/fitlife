namespace BookingService.Domain;

/// <summary>The Træner or Admin who asks for a change (#1143).</summary>
/// <param name="AccountId">The account, as in the token's <c>sub</c>.</param>
/// <param name="IsAdmin">An Admin may change every class session; also when the account is a Træner's too.</param>
public sealed record StaffAccount(string AccountId, bool IsAdmin);
