namespace MembershipService.Domain;

/// <summary>What <see cref="Membership.StartPayment"/> found (#946).</summary>
public enum PaymentStart
{
    /// <summary>A fee is owed and no other payment is in progress: the payment is marked as started, and may be charged.</summary>
    Started = 0,

    /// <summary>No fee is owed, so nothing is charged.</summary>
    NothingIsOwed = 1,

    /// <summary>Another payment of the fee started less than <see cref="Membership.PaymentStartedFor"/> ago, so nothing is charged.</summary>
    PaymentInProgress = 2,
}
