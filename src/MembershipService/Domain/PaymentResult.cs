namespace MembershipService.Domain;

/// <summary>What <see cref="Membership.RegisterPayment"/> did with a paid fee.</summary>
public enum PaymentResult
{
    /// <summary>A fee was owed and is now paid: Betaling mangler is Aktiv again, a cancelled membership stays cancelled.</summary>
    Paid = 0,

    /// <summary>The membership owes no fee (<see cref="Membership.OwesFee"/>), so nothing changed.</summary>
    NothingIsOwed = 1,
}
