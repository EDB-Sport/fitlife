namespace TrainingService.Domain;

/// <summary>A ledig tid (GLOSSARY.md): a start and a length at one centre in a personlig træner's calendar, that a member can pick (#1110).</summary>
public sealed class AvailableTime
{
    /// <summary>Creates a ledig tid.</summary>
    /// <param name="id">The time's id.</param>
    /// <param name="start">When it starts.</param>
    /// <param name="duration">How long it lasts.</param>
    /// <param name="centerId">The centre, by id only: Booking knows the centres.</param>
    /// <param name="pickedBy">The member who picked the time, or <see langword="null"/> while nobody has.</param>
    public AvailableTime(Guid id, DateTimeOffset start, TimeSpan duration, Guid centerId, Guid? pickedBy = null)
    {
        Id = id;
        Start = start;
        Duration = duration;
        CenterId = centerId;
        PickedBy = pickedBy;
    }

    /// <summary>The time's id.</summary>
    public Guid Id { get; }

    /// <summary>When the time starts.</summary>
    public DateTimeOffset Start { get; }

    /// <summary>How long the time lasts.</summary>
    public TimeSpan Duration { get; }

    /// <summary>The centre the personlig træner is at.</summary>
    public Guid CenterId { get; }

    /// <summary>The member who picked the time; <see langword="null"/> while nobody has.</summary>
    public Guid? PickedBy { get; }

    /// <summary>When the time ends.</summary>
    public DateTimeOffset End => Start + Duration;

    /// <summary>Whether a member has picked the time.</summary>
    public bool IsPicked => PickedBy is not null;

    /// <summary>Whether another time shares a moment with this one. Times that only touch, one ending as the next starts, don't overlap.</summary>
    /// <param name="start">When the other time starts.</param>
    /// <param name="duration">How long the other time lasts.</param>
    /// <returns><see langword="true"/> when they overlap.</returns>
    public bool Overlaps(DateTimeOffset start, TimeSpan duration)
    {
        return start < End && Start < start + duration;
    }
}
