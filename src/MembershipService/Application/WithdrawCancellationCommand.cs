namespace MembershipService.Application;

/// <summary>A member takes back the cancellation of their membership (Opsigelse trukket tilbage, #1289). One call, no body.</summary>
/// <param name="AccountId">The account id from the token.</param>
public sealed record WithdrawCancellationCommand(string AccountId);
