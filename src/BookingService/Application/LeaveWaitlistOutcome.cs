namespace BookingService.Application;

/// <summary>What <see cref="LeaveWaitlistCommandHandler"/> answered (#264).</summary>
public enum LeaveWaitlistOutcome
{
    /// <summary>The waitlist entry is removed and saved; the entries behind it keep their order.</summary>
    Left,

    /// <summary>The member has no waitlist entry on the class session, or the account is not a member. Nothing was saved.</summary>
    NoWaitlistEntry,

    /// <summary>There is no such class session.</summary>
    ClassSessionNotFound,

    /// <summary>Membership gave no usable answer, so Booking can't tell who the member is.</summary>
    MembershipUnavailable,
}
