namespace BookingService.Application;

/// <summary>What <see cref="ChangeClassSessionCapacityCommandHandler"/> did (#1029). Every outcome but the first saves nothing.</summary>
public enum ChangeClassSessionCapacityOutcome
{
    /// <summary>The class session has the new capacity and is saved; new seats went to the first waitlist entries.</summary>
    Changed,

    /// <summary>There is no such class session.</summary>
    ClassSessionNotFound,

    /// <summary>The class session is cancelled, so its capacity can't change.</summary>
    ClassSessionCancelled,

    /// <summary>The class session has started, so its capacity can't change.</summary>
    ClassSessionStarted,

    /// <summary>The new capacity is under 1 seat.</summary>
    CapacityUnderOne,

    /// <summary>The new capacity is over <see cref="Domain.Capacity.Max"/> seats (#1206).</summary>
    CapacityOverLimit,

    /// <summary>The new capacity is under the number of reservations.</summary>
    CapacityUnderReservations,

    /// <summary>The class session is another Træner's (#1143).</summary>
    NotYourClassSession,

    /// <summary>Personal training always has one seat (#1144).</summary>
    PersonalTrainingShape,
}
