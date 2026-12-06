namespace TrainingService.Domain;

/// <summary>What <see cref="TrainerCalendar.Remove"/> did.</summary>
public enum RemoveTimeResult
{
    /// <summary>The time is gone from the calendar.</summary>
    Removed,

    /// <summary>The calendar has no such time.</summary>
    NotFound,

    /// <summary>A member has picked the time, so it stays.</summary>
    TimePicked,
}
