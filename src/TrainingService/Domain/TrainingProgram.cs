namespace TrainingService.Domain;

/// <summary>
/// A PT-forløb (aggregate root, #1331): one member's træningspas with one personlig træner. The trainer starts it, and only
/// that trainer adds its træningspas. There is one per member and trainer; the repository keeps it to one.
/// </summary>
public sealed class TrainingProgram
{
    /// <summary>How long a PT-forløb stays active after it started or after its last træningspas (#1115).</summary>
    public static readonly TimeSpan ActiveFor = TimeSpan.FromDays(28);

    private readonly List<TrainingSession> _sessions;

    private TrainingProgram(Guid memberId, Guid trainerId, DateTimeOffset startedAt, IEnumerable<TrainingSession> sessions, int version)
    {
        MemberId = memberId;
        TrainerId = trainerId;
        StartedAt = startedAt;
        _sessions = [.. sessions];
        Version = version;
    }

    /// <summary>Gets the member.</summary>
    public Guid MemberId { get; }

    /// <summary>Gets the personlige træner's account id.</summary>
    public Guid TrainerId { get; }

    /// <summary>Gets when the trainer started it.</summary>
    public DateTimeOffset StartedAt { get; }

    /// <summary>Gets the træningspas, by start.</summary>
    public IReadOnlyList<TrainingSession> Sessions => [.. _sessions.OrderBy(session => session.Start)];

    /// <summary>Gets the stored version: 0 for one never saved. Goes up by one on every save (optimistic concurrency).</summary>
    public int Version { get; internal set; }

    /// <summary>The personlig træner starts a PT-forløb with a member.</summary>
    /// <param name="memberId">The member.</param>
    /// <param name="trainerId">The trainer's account id.</param>
    /// <param name="now">The time it starts.</param>
    /// <returns>The PT-forløb, without træningspas.</returns>
    /// <exception cref="ArgumentException">There is no member or no trainer.</exception>
    public static TrainingProgram Start(Guid memberId, Guid trainerId, DateTimeOffset now)
    {
        if (memberId == Guid.Empty)
        {
            throw new ArgumentException("A PT-forløb is always a member's.", nameof(memberId));
        }

        if (trainerId == Guid.Empty)
        {
            throw new ArgumentException("A PT-forløb always has one trainer.", nameof(trainerId));
        }

        return new TrainingProgram(memberId, trainerId, now, [], version: 0);
    }

    /// <summary>A stored PT-forløb, as it was saved; for the repository only.</summary>
    /// <param name="memberId">The member.</param>
    /// <param name="trainerId">The trainer's account id.</param>
    /// <param name="startedAt">When it started.</param>
    /// <param name="sessions">Its træningspas.</param>
    /// <param name="version">The stored version.</param>
    /// <returns>The PT-forløb.</returns>
    public static TrainingProgram Restore(Guid memberId, Guid trainerId, DateTimeOffset startedAt, IEnumerable<TrainingSession> sessions, int version)
    {
        return new TrainingProgram(memberId, trainerId, startedAt, sessions, version);
    }

    /// <summary>Adds a træningspas. Only the PT-forløb's trainer may.</summary>
    /// <param name="sessionId">The new træningspas's id.</param>
    /// <param name="trainerId">The account that adds it.</param>
    /// <param name="start">When it starts.</param>
    /// <returns>Whether it was added, or why not.</returns>
    public AddSessionResult AddSession(Guid sessionId, Guid trainerId, DateTimeOffset start)
    {
        if (trainerId != TrainerId)
        {
            return AddSessionResult.NotTheTrainer;
        }

        _sessions.Add(new TrainingSession(sessionId, start));
        return AddSessionResult.Added;
    }

    /// <summary>
    /// Whether the PT-forløb is active (#1115): it started, or has a træningspas, less than four weeks (<see cref="ActiveFor"/>)
    /// before now, or later, so a coming træningspas keeps it active. Otherwise the member is one of the trainer's former members.
    /// </summary>
    /// <param name="now">Now.</param>
    /// <returns>True when active, false when former.</returns>
    public bool IsActive(DateTimeOffset now)
    {
        DateTimeOffset latest = _sessions.Select(session => session.Start).Append(StartedAt).Max();
        return latest > now - ActiveFor;
    }

    /// <summary>Writes what was trained on a træningspas (#1113); it replaces what was written before. Only the PT-forløb's trainer may.</summary>
    /// <param name="sessionId">The træningspas.</param>
    /// <param name="trainerId">The account that writes.</param>
    /// <param name="trainingData">The træningsdata.</param>
    /// <returns>Whether they were written, or why not.</returns>
    public RecordDataResult RecordTrainingData(Guid sessionId, Guid trainerId, TrainingData trainingData)
    {
        ArgumentNullException.ThrowIfNull(trainingData);
        return Record(sessionId, trainerId, session => session with { TrainingData = trainingData });
    }

    /// <summary>
    /// Writes the member's helbredsdata on a træningspas (#1113); they replace what was written before. Only the PT-forløb's trainer
    /// may, and only while the member's Samtykke to that trainer is given.
    /// </summary>
    /// <param name="sessionId">The træningspas.</param>
    /// <param name="trainerId">The account that writes.</param>
    /// <param name="healthData">The helbredsdata.</param>
    /// <param name="consent">The member's Samtykke to the trainer, or null when there is none.</param>
    /// <returns>Whether they were written, or why not.</returns>
    public RecordDataResult RecordHealthData(Guid sessionId, Guid trainerId, HealthData healthData, Consent? consent)
    {
        ArgumentNullException.ThrowIfNull(healthData);
        if (trainerId != TrainerId)
        {
            return RecordDataResult.NotTheTrainer;
        }

        if (consent is null || consent.MemberId != MemberId || !consent.LetsRead(trainerId))
        {
            return RecordDataResult.ConsentNotGiven;
        }

        return Record(sessionId, trainerId, session => session with { HealthData = healthData });
    }

    private RecordDataResult Record(Guid sessionId, Guid trainerId, Func<TrainingSession, TrainingSession> write)
    {
        if (trainerId != TrainerId)
        {
            return RecordDataResult.NotTheTrainer;
        }

        int index = _sessions.FindIndex(session => session.Id == sessionId);
        if (index < 0)
        {
            return RecordDataResult.SessionNotFound;
        }

        _sessions[index] = write(_sessions[index]);
        return RecordDataResult.Recorded;
    }
}
