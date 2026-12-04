namespace MembershipService.Domain;

/// <summary>The outcome of <see cref="Membership.WithdrawCancellation"/> (Opsigelse trukket tilbage, #1289). A rejection changes nothing.</summary>
public enum WithdrawCancellationResult
{
    /// <summary>The cancellation is taken back: Aktiv, or Betaling mangler when a fee is owed, with no last training day.</summary>
    CancellationWithdrawn = 0,

    /// <summary>The membership isn't Opsagt: there is no cancellation to take back.</summary>
    NoCancellationToWithdraw = 1,

    /// <summary>The last training day has passed: the membership is Afsluttet.</summary>
    LastTrainingDayPassed = 2,
}
