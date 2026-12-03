namespace BookingService.Application;

/// <summary>What <see cref="ScheduleClassSessionCommandHandler"/> did (#238). Every outcome but the first saves nothing.</summary>
public enum ScheduleClassSessionOutcome
{
    /// <summary>The class session is saved.</summary>
    Scheduled,

    /// <summary>The start time is not after now.</summary>
    StartNotInTheFuture,

    /// <summary>The start time is over a year ahead (#1206).</summary>
    StartTooFarAhead,

    /// <summary>The capacity is under 1.</summary>
    CapacityUnderOne,

    /// <summary>The capacity is over <see cref="Domain.Capacity.Max"/> (#1206).</summary>
    CapacityOverLimit,

    /// <summary>The duration is under 1 minute.</summary>
    DurationUnderOneMinute,

    /// <summary>The duration is over <see cref="Domain.ClassSessionDetails.MaxDuration"/> (#1206).</summary>
    DurationOverLimit,

    /// <summary>The instructor's name is empty or white space.</summary>
    InstructorNameMissing,

    /// <summary>The instructor's name is over <see cref="Domain.Instructor.MaxNameLength"/> characters (#1206).</summary>
    InstructorNameTooLong,

    /// <summary>The centre is not in the reference data.</summary>
    CenterNotFound,

    /// <summary>The class type is not in the reference data.</summary>
    ClassTypeNotFound,

    /// <summary>A Træner chose another account to lead it (#1143).</summary>
    NotYourClassSession,

    /// <summary>The instructor leads another class session at that time (#1143).</summary>
    InstructorBusy,

    /// <summary>Personal training lasts 30 minutes and has one seat (#1144).</summary>
    PersonalTrainingShape,
}
