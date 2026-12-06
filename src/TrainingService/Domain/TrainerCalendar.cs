namespace TrainingService.Domain;

/// <summary>
/// One personlig træner's calendar of ledige tider (aggregate root, #1110). The personlig træner is in one place at a time, so no
/// two times overlap, whatever their centres.
/// </summary>
public sealed class TrainerCalendar
{
    /// <summary>The longest a ledig tid may last: four hours, as the longest class session in Booking.</summary>
    public static readonly TimeSpan MaxDuration = TimeSpan.FromMinutes(240);

    private readonly List<AvailableTime> _times;

    /// <summary>Creates the calendar of a personlig træner.</summary>
    /// <param name="personalTrainer">The account, as in the token's <c>sub</c>; not empty or white space.</param>
    /// <param name="times">The times it already has; none for a new calendar.</param>
    public TrainerCalendar(string personalTrainer, IEnumerable<AvailableTime>? times = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(personalTrainer);
        PersonalTrainer = personalTrainer;
        _times = [.. times ?? []];
    }

    /// <summary>The personlig træner's account.</summary>
    public string PersonalTrainer { get; }

    /// <summary>Goes up by one on every save, so a save on a stale copy finds no document (optimistic concurrency).</summary>
    public int Version { get; internal set; }

    /// <summary>The ledige tider, by start.</summary>
    public IReadOnlyList<AvailableTime> Times => [.. _times.OrderBy(time => time.Start)];

    /// <summary>Puts a ledig tid into the calendar. Invariants 1 to 3 in CONTEXT.md.</summary>
    /// <param name="id">The new time's id.</param>
    /// <param name="start">When it starts; after <paramref name="now"/>.</param>
    /// <param name="duration">How long it lasts; from one minute to <see cref="MaxDuration"/>.</param>
    /// <param name="centerId">The centre it is at.</param>
    /// <param name="now">The time now.</param>
    /// <returns>Whether it was added, or why not.</returns>
    public AddTimeResult Add(Guid id, DateTimeOffset start, TimeSpan duration, Guid centerId, DateTimeOffset now)
    {
        if (start <= now)
        {
            return AddTimeResult.StartNotInTheFuture;
        }

        if (duration < TimeSpan.FromMinutes(1))
        {
            return AddTimeResult.DurationUnderOneMinute;
        }

        if (duration > MaxDuration)
        {
            return AddTimeResult.DurationOverLimit;
        }

        if (_times.Any(time => time.Overlaps(start, duration)))
        {
            return AddTimeResult.OverlapsAnotherTime;
        }

        _times.Add(new AvailableTime(id, start, duration, centerId));
        return AddTimeResult.Added;
    }

    /// <summary>Takes a ledig tid out of the calendar. Invariant 4 in CONTEXT.md: not one a member has picked.</summary>
    /// <param name="id">The time's id.</param>
    /// <returns>Whether it was removed, or why not.</returns>
    public RemoveTimeResult Remove(Guid id)
    {
        AvailableTime? time = _times.Find(candidate => candidate.Id == id);
        if (time is null)
        {
            return RemoveTimeResult.NotFound;
        }

        if (time.IsPicked)
        {
            return RemoveTimeResult.TimePicked;
        }

        _times.Remove(time);
        return RemoveTimeResult.Removed;
    }
}
