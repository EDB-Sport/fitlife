namespace MembershipService.Domain;

/// <summary>The outcome of <see cref="Membership.Pause"/>, checked in the order <see cref="Membership.Pause"/> names (UC6, #248, #1108). A rejection changes nothing.</summary>
public enum PauseResult
{
    /// <summary>The pause period is kept. It replaces a pause period still to come.</summary>
    Paused = 0,

    /// <summary>The membership isn't Aktiv today: Betaling mangler, or already inside a pause period.</summary>
    MembershipNotActive = 1,

    /// <summary>The pause starts before today. Today itself is fine.</summary>
    PauseStartsInThePast = 2,

    /// <summary>The pause doesn't end after it starts: one day or less is rejected.</summary>
    PauseEndsBeforeItStarts = 3,

    /// <summary>The pause starts in the current month: the earliest start is the 1st of next month (#1108).</summary>
    PauseStartsThisMonth = 4,

    /// <summary>The pause doesn't start on the 1st of a month: a pause covers whole calendar months (#1108).</summary>
    PauseStartsInsideAMonth = 5,

    /// <summary>The pause doesn't end on the last day of a month: a pause covers whole calendar months (#1108).</summary>
    PauseEndsInsideAMonth = 6,

    /// <summary>The pause covers more than 3 whole months in a row: PauseTooLong (#1275, decided in #1125).</summary>
    PauseTooLong = 7,
}
