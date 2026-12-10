namespace BookingService.Domain;

/// <summary>What <see cref="ClassSession.ChangeCapacity"/> did (#1029).</summary>
public enum ChangeCapacityResult
{
    /// <summary>The class session has the new capacity; new seats went to the first waitlist entries.</summary>
    Changed,

    /// <summary>The class session is cancelled, so its capacity can't change.</summary>
    ClassSessionCancelled,

    /// <summary>The class session has started, so its capacity can't change.</summary>
    ClassSessionStarted,

    /// <summary>The new capacity is under 1 seat.</summary>
    CapacityUnderOne,

    /// <summary>The new capacity is over <see cref="Capacity.Max"/> seats (#1206).</summary>
    CapacityOverLimit,

    /// <summary>The new capacity is under the number of reservations; no reservation is cancelled to make room.</summary>
    CapacityUnderReservations,

    /// <summary>Personal training always has one seat (#1144).</summary>
    PersonalTrainingShape,
}
