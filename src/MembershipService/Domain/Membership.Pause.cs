namespace MembershipService.Domain;

/// <summary>The pause period of a <see cref="Membership"/> (UC6, #1108). In its own file for the 300-line limit.</summary>
public sealed partial class Membership
{
    /// <summary>
    /// Pauses the membership from <paramref name="from"/> to <paramref name="to"/>, both included (UC6). There is one pause
    /// period: a new one replaces one still to come. A pause covers whole calendar months, from the 1st of next month at the
    /// earliest (#1108). The rules are checked in this order: not Aktiv, starts before today, starts this month, doesn't end
    /// after it starts, starts on another day than the 1st, ends on another day than the last of a month.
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

        PausedFrom = from;
        PausedTo = to;
        return PauseResult.Paused;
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

    private bool IsInPausePeriodOn(DateOnly day)
    {
        return PausedFrom is { } from && PausedTo is { } to && from <= day && day <= to;
    }
}
