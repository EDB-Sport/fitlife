namespace TrainingService.Domain;

/// <summary>
/// A member's Samtykke to share their helbredsdata with one personlig træner (#1112, principle P4). It names that trainer,
/// so it never follows whoever the member's trainer becomes; the member gives it, withdraws it and may give it again.
/// </summary>
public sealed class Consent
{
    private Consent(Guid memberId, Guid trainerId, DateTimeOffset givenAt, DateTimeOffset? withdrawnAt)
    {
        MemberId = memberId;
        TrainerId = trainerId;
        GivenAt = givenAt;
        WithdrawnAt = withdrawnAt;
    }

    /// <summary>Gets the member who gives it.</summary>
    public Guid MemberId { get; }

    /// <summary>Gets the account id of the personlige træner it is given to.</summary>
    public Guid TrainerId { get; }

    /// <summary>Gets when it was last given.</summary>
    public DateTimeOffset GivenAt { get; private set; }

    /// <summary>Gets when it was withdrawn; null while it is given.</summary>
    public DateTimeOffset? WithdrawnAt { get; private set; }

    /// <summary>Goes up by one on every save, so a save on a stale copy finds no document and can't undo a withdrawal (optimistic concurrency).</summary>
    public int Version { get; internal set; }

    /// <summary>Gets a value indicating whether it is given now.</summary>
    public bool IsGiven => WithdrawnAt is null;

    /// <summary>The member gives their Samtykke to one trainer.</summary>
    /// <param name="memberId">The member.</param>
    /// <param name="trainerId">The personlige træner's account id.</param>
    /// <param name="now">The time it is given.</param>
    /// <returns>The given Samtykke.</returns>
    /// <exception cref="ArgumentException">There is no member or no trainer.</exception>
    public static Consent Give(Guid memberId, Guid trainerId, DateTimeOffset now)
    {
        if (memberId == Guid.Empty)
        {
            throw new ArgumentException("A Samtykke is always a member's.", nameof(memberId));
        }

        if (trainerId == Guid.Empty)
        {
            throw new ArgumentException("A Samtykke is always given to one trainer.", nameof(trainerId));
        }

        return new Consent(memberId, trainerId, now, withdrawnAt: null);
    }

    /// <summary>A stored Samtykke, as it was saved; for the repository only.</summary>
    /// <param name="memberId">The member.</param>
    /// <param name="trainerId">The trainer's account id.</param>
    /// <param name="givenAt">When it was last given.</param>
    /// <param name="withdrawnAt">When it was withdrawn, or null.</param>
    /// <param name="version">The version it was saved with.</param>
    /// <returns>The Samtykke.</returns>
    public static Consent Restore(Guid memberId, Guid trainerId, DateTimeOffset givenAt, DateTimeOffset? withdrawnAt, int version)
    {
        return new Consent(memberId, trainerId, givenAt, withdrawnAt) { Version = version };
    }

    /// <summary>The member gives it again. A Samtykke that is given keeps the time it was given.</summary>
    /// <param name="now">The time it is given again.</param>
    /// <returns>True if it had been withdrawn and is given now; false if it was given, so there is nothing to save.</returns>
    public bool GiveAgain(DateTimeOffset now)
    {
        if (IsGiven)
        {
            return false;
        }

        GivenAt = now;
        WithdrawnAt = null;
        return true;
    }

    /// <summary>The member withdraws it; from now on the trainer reads no helbredsdata.</summary>
    /// <param name="now">The time it is withdrawn.</param>
    /// <returns>True if it was given and is withdrawn now; false if it had been withdrawn before.</returns>
    public bool Withdraw(DateTimeOffset now)
    {
        if (!IsGiven)
        {
            return false;
        }

        WithdrawnAt = now;
        return true;
    }

    /// <summary>Whether the account may read the member's helbredsdata: only the trainer it is given to, while it is given.</summary>
    /// <param name="readerAccountId">The account that reads.</param>
    /// <returns>True if it may.</returns>
    public bool LetsRead(Guid readerAccountId)
    {
        return IsGiven && TrainerId == readerAccountId;
    }

    /// <summary>A read of the member's helbredsdata, with who and when for the member's log; refused without the Samtykke.</summary>
    /// <param name="readerAccountId">The account that reads.</param>
    /// <param name="now">The time of the read.</param>
    /// <returns>The log entry, or null when the account may not read.</returns>
    public HealthDataRead? ReadHealthData(Guid readerAccountId, DateTimeOffset now)
    {
        if (!LetsRead(readerAccountId))
        {
            return null;
        }

        return new HealthDataRead(MemberId, readerAccountId, now);
    }
}
