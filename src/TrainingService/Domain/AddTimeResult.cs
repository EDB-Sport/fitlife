namespace TrainingService.Domain;

/// <summary>What <see cref="TrainerCalendar.Add"/> did.</summary>
public enum AddTimeResult
{
    /// <summary>The time is in the calendar.</summary>
    Added,

    /// <summary>The start is now or in the past.</summary>
    StartNotInTheFuture,

    /// <summary>The length is under one minute.</summary>
    DurationUnderOneMinute,

    /// <summary>The length is over <see cref="TrainerCalendar.MaxDuration"/>.</summary>
    DurationOverLimit,

    /// <summary>Another time in the calendar shares a moment with it, at any centre.</summary>
    OverlapsAnotherTime,
}
