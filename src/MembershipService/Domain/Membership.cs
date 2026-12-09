namespace MembershipService.Domain;

/// <summary>Medlemskab: a member's agreement with FitLife. Refers to its <see cref="Member"/> by id only.</summary>
public sealed partial class Membership
{
    /// <summary>How many days after payment went missing the payment deadline passes (#754, option 1).</summary>
    public const int PaymentDeadlineDays = 7;

    /// <summary>How long a started payment blocks another (#946).</summary>
    public static readonly TimeSpan PaymentStartedFor = TimeSpan.FromMinutes(1);

    private Membership(Guid id, Guid memberId, MembershipType type, MembershipStatus status, DateOnly startDate)
    {
        Id = id;
        MemberId = memberId;
        Type = type;
        Status = status;
        StartDate = startDate;
    }

    /// <summary>The membership id.</summary>
    public Guid Id { get; }

    /// <summary>
    /// The stored version this copy was read at or saved as, set by the repository; 0 before it is stored, and for a membership
    /// stored before #945. A save made from an older version is refused (<see cref="ConcurrencyConflictException"/>).
    /// </summary>
    public int Version { get; internal set; }

    /// <summary>The member the membership belongs to.</summary>
    public Guid MemberId { get; }

    /// <summary>The kind of membership.</summary>
    public MembershipType Type { get; private set; }

    /// <summary>
    /// The stored status: <see cref="MembershipStatus.Active"/>, <see cref="MembershipStatus.PaymentMissing"/> or
    /// <see cref="MembershipStatus.Cancelled"/>. It doesn't look at the dates; the status on a given day is <see cref="StatusOn"/>.
    /// </summary>
    public MembershipStatus Status { get; private set; }

    /// <summary>The day the membership started.</summary>
    public DateOnly StartDate { get; }

    /// <summary>The latest monthly charge (Opkrævning), paid or declined; null before the first one.</summary>
    public MembershipCharge? LastCharge { get; private set; }

    /// <summary>The first day of the pause period, both days included; null without one.</summary>
    public DateOnly? PausedFrom { get; private set; }

    /// <summary>The last day of the pause period; null without one.</summary>
    public DateOnly? PausedTo { get; private set; }

    /// <summary>The last day of the membership after the member cancelled it: it ends the day after (UC8); null when it isn't cancelled.</summary>
    public DateOnly? LastTrainingDay { get; private set; }

    /// <summary>
    /// The monthly fees a cancelled membership still owes, one for each declined charge (#920). Betaling mangler says itself that
    /// one fee is owed, so for <see cref="MembershipStatus.PaymentMissing"/> these are the fees owed on top of it, kept when a
    /// cancellation is taken back (#1289); 0 for Aktiv.
    /// </summary>
    public int OwedFees { get; private set; }

    /// <summary>Whether a fee can be paid (<see cref="RegisterPayment"/>): Betaling mangler, or a cancelled membership with <see cref="OwedFees"/>.</summary>
    public bool OwesFee => Status == MembershipStatus.PaymentMissing || OwedFees > 0;

    /// <summary>The day the membership became Betaling mangler; null when it isn't (#863).</summary>
    public DateOnly? PaymentMissingSince { get; private set; }

    /// <summary>When a payment of a missing fee started (Betaling i gang, #946); null when none is in progress.</summary>
    public DateTimeOffset? PaymentStartedAt { get; private set; }

    /// <summary>
    /// When the Personalemedlemskab last started (#1335): <see cref="StartForStaff"/>, <see cref="BecomeStaff"/>, also when a
    /// staff role is given back. A token written before it doesn't end it (<see cref="EndStaffMembership"/>). Null for a
    /// Standard membership, and for a Personalemedlemskab stored before #1335.
    /// </summary>
    public DateTimeOffset? StaffSince { get; private set; }

    /// <summary>
    /// Betalingsfrist (#1023): the day <see cref="PaymentDeadlinePassed"/> becomes true, <see cref="PaymentDeadlineDays"/> days after
    /// <see cref="PaymentMissingSince"/>. Null unless that day is known and the missing fee is still owed: the membership is Betaling
    /// mangler, or was cancelled as Betaling mangler and hasn't paid (#1174).
    /// </summary>
    public DateOnly? PaymentDeadline => PaymentMissingSince is { } since && OwesFee
        ? since.AddDays(PaymentDeadlineDays)
        : null;

    /// <summary>Whether the passed payment deadline of this Betaling mangler was announced; false again once it is paid (#863).</summary>
    public bool PaymentDeadlineAnnounced { get; private set; }

    /// <summary>Whether the stored status is <see cref="MembershipStatus.Active"/>. A pause period isn't counted: use <see cref="IsActiveOn"/>.</summary>
    public bool IsActive => Status == MembershipStatus.Active;

    /// <summary>
    /// The first fee at Indmeldelse (#1294, Lucas's decision in #1176): the share of the monthly fee for the days left of the
    /// joining month, the joining day included, rounded to whole øre (half an øre up). Joining on the 1st pays the full fee;
    /// the monthly charge on the 1st (Opkrævning) is always the full fee.
    /// </summary>
    /// <param name="monthlyFeeDkk">The monthly fee in Danish kroner.</param>
    /// <param name="joiningDay">The day the member joins.</param>
    /// <returns>The first fee in Danish kroner, with at most two decimals.</returns>
    public static decimal FirstFee(decimal monthlyFeeDkk, DateOnly joiningDay)
    {
        int daysInMonth = DateTime.DaysInMonth(joiningDay.Year, joiningDay.Month);
        int daysLeft = daysInMonth - joiningDay.Day + 1;
        return decimal.Round(monthlyFeeDkk * daysLeft / daysInMonth, 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// A new membership starts the day the member joins, with Betaling mangler until the first fee is paid
    /// (<see cref="MarkPaid"/>), so an interrupted join never gives access without a paid fee (TO-BE-kontekst §8, UC5).
    /// </summary>
    /// <param name="memberId">The member who joined.</param>
    /// <param name="startDate">Today.</param>
    /// <returns>The new membership.</returns>
    public static Membership Start(Guid memberId, DateOnly startDate)
    {
        return new Membership(Guid.NewGuid(), memberId, MembershipType.Standard, MembershipStatus.PaymentMissing, startDate)
        {
            PaymentMissingSince = startDate,
        };
    }

    /// <summary>
    /// A Personalemedlemskab for a Træner or Admin (#1140): free, so it is Aktiv from the start and never charged. It starts
    /// today, the UTC date of <paramref name="now"/>, and saves <paramref name="now"/> as <see cref="StaffSince"/> (#1335).
    /// </summary>
    /// <param name="memberId">The member, an account with Træner or Admin.</param>
    /// <param name="now">Now.</param>
    /// <returns>The new membership.</returns>
    public static Membership StartForStaff(Guid memberId, DateTimeOffset now)
    {
        return new Membership(Guid.NewGuid(), memberId, MembershipType.Staff, MembershipStatus.Active, DateOnly.FromDateTime(now.UtcDateTime))
        {
            StaffSince = now,
        };
    }

    /// <summary>
    /// A member who is given Træner or Admin (#1140, review on #1142), or whose ended Personalemedlemskab gets a staff role back
    /// (#1162): the membership becomes the Personalemedlemskab, started <paramref name="now"/> (<see cref="StaffSince"/>, #1335).
    /// It is Aktiv from now, owes nothing, has no payment deadline and no last training day, and is never charged again.
    /// </summary>
    /// <param name="now">Now.</param>
    public void BecomeStaff(DateTimeOffset now)
    {
        StaffSince = now;
        Type = MembershipType.Staff;
        Status = MembershipStatus.Active;
        OwedFees = 0;
        PaymentMissingSince = null;
        PaymentDeadlineAnnounced = false;
        PaymentStartedAt = null;
        LastTrainingDay = null;
    }

    /// <summary>The membership fee was paid: the membership gives access and the right to book.</summary>
    public void MarkPaid()
    {
        Status = MembershipStatus.Active;
        PaymentMissingSince = null;
        PaymentDeadlineAnnounced = false;
    }

    /// <summary>
    /// Where the membership is on a day: Afsluttet after the <see cref="LastTrainingDay"/> of a cancelled membership; Pause from
    /// <see cref="PausedFrom"/> to <see cref="PausedTo"/>, both included, when the stored status is Aktiv; else the stored status
    /// (TO-BE-kontekst §8). A cancelled membership is Opsagt inside a pause period too. No background job: the dates decide.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <returns>The status on that day.</returns>
    public MembershipStatus StatusOn(DateOnly day)
    {
        if (Status == MembershipStatus.Cancelled && day > LastTrainingDay)
        {
            return MembershipStatus.Ended;
        }

        if (Status != MembershipStatus.Active)
        {
            return Status;
        }

        if (IsInPausePeriodOn(day))
        {
            return MembershipStatus.Paused;
        }

        return MembershipStatus.Active;
    }

    /// <summary>
    /// Whether the membership is Afsluttet on a day: then the member may join again, with a new membership (#1041). Every
    /// other status is already a member.
    /// </summary>
    /// <param name="day">The day, usually today.</param>
    /// <returns>True when the status on that day is <see cref="MembershipStatus.Ended"/>.</returns>
    public bool HasEndedOn(DateOnly day)
    {
        return StatusOn(day) == MembershipStatus.Ended;
    }

    /// <summary>Whether the membership gives access and the right to book on a day.</summary>
    /// <param name="day">The day.</param>
    /// <returns>True when the status on that day is Aktiv.</returns>
    public bool IsActiveOn(DateOnly day)
    {
        return StatusOn(day) == MembershipStatus.Active;
    }

    /// <summary>
    /// Whether the member may book and enter on a day: the status is Aktiv, or Opsagt until the membership ends after its
    /// <see cref="LastTrainingDay"/> (#913, the group's decision in #203), as a member who has given notice keeps the
    /// membership they had. So Opsagt may not book while it owes a fee (<see cref="OwedFees"/>, also the missing fee of a
    /// Betaling mangler that was cancelled), nor inside its pause period. Not with Betaling mangler, not in a pause period,
    /// not once Afsluttet.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <returns>True when the status on that day is Aktiv, or Opsagt with no fee owed and outside the pause period.</returns>
    public bool MayBookOn(DateOnly day)
    {
        return StatusOn(day) switch
        {
            MembershipStatus.Active => true,
            MembershipStatus.Cancelled => OwedFees == 0 && !IsInPausePeriodOn(day),
            _ => false,
        };
    }

    private bool IsInPausePeriodOn(DateOnly day)
    {
        return PausedFrom is { } from && PausedTo is { } to && from <= day && day <= to;
    }

    /// <summary>Whether memberships are charged on a day: the first day of a month.</summary>
    /// <param name="day">The day.</param>
    /// <returns>True on the first day of a month.</returns>
    public static bool IsChargeDay(DateOnly day)
    {
        return day.Day == 1;
    }

    /// <summary>
    /// Starts this month's charge (UC18), when one is due: on a charge day, once per month, for a membership that is Aktiv that
    /// day, or Opsagt, which is charged until its last training day and not once it is Afsluttet (#910). A membership that
    /// started that day has paid its first fee by joining. Store the membership before the charge, so a month is never
    /// charged twice.
    /// </summary>
    /// <param name="today">Today.</param>
    /// <returns>True when the fee is to be charged now.</returns>
    public bool TryStartMonthlyCharge(DateOnly today)
    {
        var charge = new MembershipCharge(today);
        // Staff pay no membership fee (#1140)
        bool isCharged = Type != MembershipType.Staff && (StatusOn(today) is MembershipStatus.Active or MembershipStatus.Cancelled);
        if (!IsChargeDay(today) || StartDate == today || !isCharged || LastCharge == charge)
        {
            return false;
        }

        LastCharge = charge;
        return true;
    }

    /// <summary>
    /// The monthly charge didn't go through: Aktiv becomes Betaling mangler from <paramref name="today"/> (TO-BE-kontekst §8,
    /// UC18). An Opsagt membership stays Opsagt, with the same last training day, and owes that month's fee; it gets no
    /// payment deadline (#920). Any other stored status stays.
    /// </summary>
    /// <param name="today">Today: the day an Aktiv membership's payment went missing.</param>
    public void RegisterDeclinedCharge(DateOnly today)
    {
        if (Status == MembershipStatus.Active)
        {
            Status = MembershipStatus.PaymentMissing;
            PaymentMissingSince = today;
        }
        else if (Status == MembershipStatus.Cancelled)
        {
            OwedFees++;
        }
    }

    /// <summary>
    /// Whether the payment deadline has passed on a day (#863): the membership has a <see cref="PaymentDeadline"/> (#1174), and the
    /// day is at least <see cref="PaymentDeadlineDays"/> days after payment went missing.
    /// </summary>
    /// <param name="day">The day, usually today.</param>
    /// <returns>True from day 7 on.</returns>
    public bool PaymentDeadlinePassed(DateOnly day)
    {
        return PaymentDeadline is { } deadline && day >= deadline;
    }

    /// <summary>
    /// Records once that the passed payment deadline is announced (#863). A Betaling mangler stored before the day was kept gets
    /// <paramref name="today"/> as that day instead, so nobody is announced at once. A Betaling mangler cancelled before its deadline
    /// is announced the same way (#1174). Save the membership before announcing it.
    /// </summary>
    /// <param name="today">Today.</param>
    /// <returns>What to save and announce.</returns>
    public PaymentDeadlineCheck CheckPaymentDeadline(DateOnly today)
    {
        if (PaymentDeadlineAnnounced)
        {
            return PaymentDeadlineCheck.Nothing;
        }

        if (Status == MembershipStatus.PaymentMissing && PaymentMissingSince is null)
        {
            PaymentMissingSince = today;
            return PaymentDeadlineCheck.DayRecorded;
        }

        if (!PaymentDeadlinePassed(today))
        {
            return PaymentDeadlineCheck.Nothing;
        }

        PaymentDeadlineAnnounced = true;
        return PaymentDeadlineCheck.Passed;
    }

    /// <summary>How many whole calendar months a pause covers at most, in a row (#1275, decided in #1125).</summary>
    public const int LongestPauseMonths = 3;

    /// <summary>
    /// Pauses the membership from <paramref name="from"/> to <paramref name="to"/>, both included (UC6). There is one pause
    /// period: a new one replaces one still to come. A pause covers whole calendar months, from the 1st of next month at the
    /// earliest and at most <see cref="LongestPauseMonths"/> in a row (#1108, #1275). The rules are checked in this order:
    /// not Aktiv, starts before today, starts this month, doesn't end after it starts, starts on another day than the 1st,
    /// ends on another day than the last of a month, more whole months than <see cref="LongestPauseMonths"/>.
    /// </summary>
    /// <param name="from">The first day of the pause.</param>
    /// <param name="to">The last day of the pause, the last day of a month after <paramref name="from"/>.</param>
    /// <param name="today">Today.</param>
    /// <returns><see cref="PauseResult.Paused"/>, or why the pause was rejected.</returns>
    public PauseResult Pause(DateOnly from, DateOnly to, DateOnly today)
    {
        if (StatusOn(today) != MembershipStatus.Active)
        {
            return PauseResult.MembershipNotActive;
        }

        if (from < today)
        {
            return PauseResult.PauseStartsInThePast;
        }

        if (from.Year == today.Year && from.Month == today.Month)
        {
            return PauseResult.PauseStartsThisMonth;
        }

        if (to <= from)
        {
            return PauseResult.PauseEndsBeforeItStarts;
        }

        if (from.Day != 1)
        {
            return PauseResult.PauseStartsInsideAMonth;
        }

        if (to.AddDays(1).Day != 1)
        {
            return PauseResult.PauseEndsInsideAMonth;
        }

        if (WholeMonthsBetween(from, to) > LongestPauseMonths)
        {
            return PauseResult.PauseTooLong;
        }

        PausedFrom = from;
        PausedTo = to;
        return PauseResult.Paused;
    }

    // The whole months from the 1st of from's month to the last day of to's month, both months included (#1275)
    private static int WholeMonthsBetween(DateOnly from, DateOnly to)
    {
        return ((to.Year * 12) + to.Month) - ((from.Year * 12) + from.Month) + 1;
    }

    /// <summary>Whether the pause period is running or still to come on a day: it has one, and its last day isn't before it.</summary>
    /// <param name="day">The day, usually today.</param>
    /// <returns>True while the pause period isn't over.</returns>
    public bool HasPauseNotOverOn(DateOnly day)
    {
        return PausedTo is { } to && day <= to;
    }

    /// <summary>
    /// Ends the pause early (UC6): a pause period that isn't over on <paramref name="today"/>, running or still to come, is
    /// removed, so the membership is Aktiv from today.
    /// </summary>
    /// <param name="today">Today.</param>
    /// <returns><see cref="EndPauseResult.PauseEnded"/>, or <see cref="EndPauseResult.NoPauseToEnd"/>.</returns>
    public EndPauseResult EndPause(DateOnly today)
    {
        if (!HasPauseNotOverOn(today))
        {
            return EndPauseResult.NoPauseToEnd;
        }

        PausedFrom = null;
        PausedTo = null;
        return EndPauseResult.PauseEnded;
    }

    /// <summary>
    /// The account no longer holds Træner or Admin (#1162, Lucas's decision): the Personalemedlemskab ends that day, so it is
    /// Afsluttet from <paramref name="today"/> and its last training day is the day before. The account keeps its log-in and
    /// Medlem, and can join again. Any other membership, or one that has ended, is left as it is. So is one the token was
    /// written before (#1335, <see cref="WrittenBeforeStaffSince"/>): a token keeps its roles for up to an hour (ADR 009).
    /// </summary>
    /// <param name="today">Today, the first day without a staff role.</param>
    /// <param name="tokenIssuedAt">When the token without a staff role was written (its <c>iat</c>); null when it has none.</param>
    /// <returns>True when the Personalemedlemskab was ended.</returns>
    public bool EndStaffMembership(DateOnly today, DateTimeOffset? tokenIssuedAt)
    {
        if (Type != MembershipType.Staff || StatusOn(today) is MembershipStatus.Cancelled or MembershipStatus.Ended)
        {
            return false;
        }

        if (WrittenBeforeStaffSince(tokenIssuedAt))
        {
            return false;
        }

        LastTrainingDay = today.AddDays(-1);
        PausedFrom = null;
        PausedTo = null;
        Status = MembershipStatus.Cancelled;
        return true;
    }

    // The token's iat is whole seconds, so StaffSince is compared in whole seconds too: a token from the second the
    // Personalemedlemskab started may be older, and is given the benefit of the doubt; one from the next second ends it. A
    // token without iat, or a Personalemedlemskab stored without StaffSince, ends it as before #1335
    private bool WrittenBeforeStaffSince(DateTimeOffset? tokenIssuedAt)
    {
        return tokenIssuedAt is { } issuedAt
            && StaffSince is { } staffSince
            && issuedAt.ToUnixTimeSeconds() <= staffSince.ToUnixTimeSeconds();
    }

    /// <summary>
    /// The member cancels the membership with one month's notice from the first day of the coming month (TO-BE-kontekst §8,
    /// UC8): the last training day is the last day of the month after <paramref name="today"/>'s month, and the membership is
    /// Opsagt until then. Aktiv, Pause and Betaling mangler can all be cancelled. The missing fee of Betaling mangler is
    /// still owed afterwards (#920).
    /// </summary>
    /// <param name="today">Today.</param>
    /// <returns><see cref="CancelResult.Cancelled"/>, or <see cref="CancelResult.MembershipAlreadyCancelled"/>.</returns>
    public CancelResult Cancel(DateOnly today)
    {
        // Staff always have a membership while they hold the role (#1140)
        if (Type == MembershipType.Staff)
        {
            return CancelResult.StaffMembershipKept;
        }

        if (StatusOn(today) is MembershipStatus.Cancelled or MembershipStatus.Ended)
        {
            return CancelResult.MembershipAlreadyCancelled;
        }

        // The first day of today's month plus two months, minus one day: the year changes by itself (Dec, Jan)
        LastTrainingDay = new DateOnly(today.Year, today.Month, 1).AddMonths(2).AddDays(-1);
        if (Status == MembershipStatus.PaymentMissing)
        {
            // Betaling mangler's own fee joins any owed on top of it (#1289)
            OwedFees++;
        }

        Status = MembershipStatus.Cancelled;
        return CancelResult.Cancelled;
    }

    /// <summary>
    /// The member takes back the cancellation (Opsigelse trukket tilbage, #1289, Lucas's decision in #1228, option 1): up to
    /// and including the last training day, Opsagt is Aktiv again with no last training day. A membership that owes a fee
    /// (<see cref="OwedFees"/>, as after cancelling Betaling mangler) is Betaling mangler again, with the day payment went
    /// missing and so its payment deadline kept, and still owes the fees beyond the missing one; one that started owing while
    /// Opsagt has had payment missing since today.
    /// A pause period is kept.
    /// </summary>
    /// <param name="today">Today.</param>
    /// <returns>
    /// <see cref="WithdrawCancellationResult.CancellationWithdrawn"/>, or <see cref="WithdrawCancellationResult.NoCancellationToWithdraw"/>
    /// when it isn't Opsagt, or <see cref="WithdrawCancellationResult.LastTrainingDayPassed"/> when it is Afsluttet.
    /// </returns>
    public WithdrawCancellationResult WithdrawCancellation(DateOnly today)
    {
        if (Status != MembershipStatus.Cancelled)
        {
            return WithdrawCancellationResult.NoCancellationToWithdraw;
        }

        if (StatusOn(today) == MembershipStatus.Ended)
        {
            return WithdrawCancellationResult.LastTrainingDayPassed;
        }

        LastTrainingDay = null;
        if (OwedFees > 0)
        {
            // Betaling mangler owes one fee by itself; the others stay owed on top of it
            OwedFees--;
            PaymentMissingSince ??= today;
            Status = MembershipStatus.PaymentMissing;
        }
        else
        {
            Status = MembershipStatus.Active;
        }

        return WithdrawCancellationResult.CancellationWithdrawn;
    }

    /// <summary>
    /// Starts a payment of a missing fee (Betaling i gang, #946): when a fee is owed (<see cref="OwesFee"/>) and no other
    /// payment started less than <see cref="PaymentStartedFor"/> ago, <see cref="PaymentStartedAt"/> becomes
    /// <paramref name="now"/>. Save the membership before the charge, so a second request reads the mark and isn't charged.
    /// The mark expires, so a payment that never got an answer doesn't block the member for good.
    /// </summary>
    /// <param name="now">Now.</param>
    /// <returns><see cref="PaymentStart.Started"/>, or why nothing may be charged.</returns>
    public PaymentStart StartPayment(DateTimeOffset now)
    {
        if (!OwesFee)
        {
            return PaymentStart.NothingIsOwed;
        }

        if (PaymentStartedAt is { } started && now < started + PaymentStartedFor)
        {
            return PaymentStart.PaymentInProgress;
        }

        PaymentStartedAt = now;
        return PaymentStart.Started;
    }

    /// <summary>The charge of a started payment was declined: the mark is removed, so the member can try again (#946).</summary>
    public void EndPaymentAttempt()
    {
        PaymentStartedAt = null;
    }

    /// <summary>
    /// The member paid a missing fee: Betaling mangler becomes Aktiv (TO-BE-kontekst §8, UC18) once it owes no fee on top (#1289), and a cancelled membership owes
    /// one fee less, with nothing else changed, also after its last training day (#920); once it owes none, its payment deadline
    /// stops (#1174). When no fee is owed
    /// (<see cref="OwesFee"/>), nothing changes.
    /// </summary>
    /// <returns><see cref="PaymentResult.Paid"/>, or <see cref="PaymentResult.NothingIsOwed"/>.</returns>
    public PaymentResult RegisterPayment()
    {
        if (!OwesFee)
        {
            return PaymentResult.NothingIsOwed;
        }

        if (Status == MembershipStatus.PaymentMissing && OwedFees > 0)
        {
            // A fee owed on top of the missing one (#1289): still Betaling mangler until the last is paid
            OwedFees--;
        }
        else if (Status == MembershipStatus.PaymentMissing)
        {
            MarkPaid();
        }
        else if (--OwedFees == 0)
        {
            PaymentMissingSince = null;
            PaymentDeadlineAnnounced = false;
        }

        PaymentStartedAt = null;
        return PaymentResult.Paid;
    }
}
