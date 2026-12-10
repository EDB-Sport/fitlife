namespace BookingService.Domain;

/// <summary>What <see cref="ClassSession.ChangeStart"/> did.</summary>
public enum ChangeStartResult
{
    /// <summary>The class session has the new start; its reservations and waitlist entries are kept.</summary>
    Changed,

    /// <summary>The class session is cancelled, so its start can't change.</summary>
    ClassSessionCancelled,

    /// <summary>The new start is now or in the past.</summary>
    StartNotInTheFuture,

    /// <summary>The new start is over a year ahead (#1206).</summary>
    StartTooFarAhead,

    /// <summary>The class session has started, so its start can't change (#538).</summary>
    ClassSessionStarted,
}
