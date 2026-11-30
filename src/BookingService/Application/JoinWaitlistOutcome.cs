namespace BookingService.Application;

/// <summary>How far <see cref="JoinWaitlistCommandHandler"/> got (#263).</summary>
public enum JoinWaitlistOutcome
{
    /// <summary>The class session decided; <see cref="JoinWaitlistResult.Waitlist"/> says what.</summary>
    Answered,

    /// <summary>The account is not a member, or the membership isn't Aktiv: a waitlist entry turns into a reservation by itself.</summary>
    MembershipNotActive,

    /// <summary>Membership gave no usable answer, so Booking can't tell whether the member may book.</summary>
    MembershipUnavailable,

    /// <summary>There is no such class session.</summary>
    ClassSessionNotFound,
}
