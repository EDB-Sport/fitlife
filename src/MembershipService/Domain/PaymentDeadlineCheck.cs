namespace MembershipService.Domain;

/// <summary>What <see cref="Membership.CheckPaymentDeadline"/> found (#863).</summary>
public enum PaymentDeadlineCheck
{
    /// <summary>Nothing to save or announce.</summary>
    Nothing,

    /// <summary>A Betaling mangler stored before #863 got today as the day payment went missing: save it, announce nothing.</summary>
    DayRecorded,

    /// <summary>The payment deadline passed and is now recorded as announced: save it, then publish PaymentDeadlinePassed.</summary>
    Passed,
}
