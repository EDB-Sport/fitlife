namespace BookingService.Domain;

/// <summary>What <see cref="ClassSession.LeaveWaitlist"/> did.</summary>
public enum LeaveWaitlistResult
{
    /// <summary>The member's waitlist entry was removed; the entries behind it keep their order.</summary>
    Left,

    /// <summary>The member has no waitlist entry on the class session, so nothing changed.</summary>
    NoWaitlistEntry,
}
