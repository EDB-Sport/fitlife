namespace MembershipService.Domain;

/// <summary>
/// How the repository rebuilds a stored <see cref="Membership"/>, without the rules of the commands: they were checked
/// when it was stored. In its own file for the 300-line limit.
/// </summary>
public sealed partial class Membership
{
    /// <summary>
    /// Rebuilds a stored membership. A stored pause period is given back with <see cref="RestorePausePeriod"/>, a stored last
    /// training day with <see cref="RestoreLastTrainingDay"/>, stored owed fees with <see cref="RestoreOwedFees"/>.
    /// </summary>
    /// <param name="id">The membership id.</param>
    /// <param name="memberId">The member id.</param>
    /// <param name="type">The kind of membership.</param>
    /// <param name="status">The stored status.</param>
    /// <param name="startDate">The start date.</param>
    /// <returns>The membership.</returns>
    public static Membership Restore(Guid id, Guid memberId, MembershipType type, MembershipStatus status, DateOnly startDate)
    {
        return new Membership(id, memberId, type, status, startDate);
    }

    /// <summary>Gives a restored membership back its stored monthly charge. Only the repository calls it.</summary>
    /// <param name="lastCharge">The stored charge, or null.</param>
    internal void RestoreLastCharge(MembershipCharge? lastCharge)
    {
        LastCharge = lastCharge;
    }

    /// <summary>Gives a restored membership back its stored <see cref="PaymentStartedAt"/> (#946). Only the repository calls it.</summary>
    /// <param name="paymentStartedAt">The stored moment, or null.</param>
    internal void RestorePaymentStarted(DateTimeOffset? paymentStartedAt)
    {
        PaymentStartedAt = paymentStartedAt;
    }

    /// <summary>Gives a restored membership back its stored <see cref="OwedFees"/>. Only the repository calls it.</summary>
    /// <param name="owedFees">The stored number of fees.</param>
    internal void RestoreOwedFees(int owedFees)
    {
        OwedFees = owedFees;
    }

    /// <summary>Gives a restored membership back its stored payment deadline state (#863). Only the repository calls it.</summary>
    /// <param name="paymentMissingSince">The stored day payment went missing, or null.</param>
    /// <param name="paymentDeadlineAnnounced">Whether the passed deadline was announced.</param>
    internal void RestorePaymentDeadline(DateOnly? paymentMissingSince, bool paymentDeadlineAnnounced)
    {
        PaymentMissingSince = paymentMissingSince;
        PaymentDeadlineAnnounced = paymentDeadlineAnnounced;
    }

    /// <summary>
    /// Gives a restored membership back its stored pause period, without the rules of <see cref="Pause"/>: they were checked
    /// when it was stored. Only the repository calls it, while it rebuilds a membership.
    /// </summary>
    /// <param name="pausedFrom">The stored first day, or null.</param>
    /// <param name="pausedTo">The stored last day, or null.</param>
    internal void RestorePausePeriod(DateOnly? pausedFrom, DateOnly? pausedTo)
    {
        PausedFrom = pausedFrom;
        PausedTo = pausedTo;
    }

    /// <summary>
    /// Gives a restored membership back its stored last training day, without the rules of <see cref="Cancel"/>: they were
    /// checked when it was stored. Only the repository calls it, while it rebuilds a membership.
    /// </summary>
    /// <param name="lastTrainingDay">The stored last training day, or null.</param>
    internal void RestoreLastTrainingDay(DateOnly? lastTrainingDay)
    {
        LastTrainingDay = lastTrainingDay;
    }

    /// <summary>Gives a restored membership back its stored <see cref="StaffSince"/> (#1335). Only the repository calls it.</summary>
    /// <param name="staffSince">The stored moment, or null.</param>
    internal void RestoreStaffSince(DateTimeOffset? staffSince)
    {
        StaffSince = staffSince;
    }
}
