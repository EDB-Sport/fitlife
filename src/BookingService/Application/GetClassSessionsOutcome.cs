namespace BookingService.Application;

/// <summary>What <see cref="GetClassSessionsQueryHandler"/> answered (#1205).</summary>
public enum GetClassSessionsOutcome
{
    /// <summary>The class schedule of the window.</summary>
    Listed,

    /// <summary>The window's last day is before its first day.</summary>
    WindowEndsBeforeStart,

    /// <summary>The window is longer than the class schedule answers.</summary>
    WindowTooLong,
}
