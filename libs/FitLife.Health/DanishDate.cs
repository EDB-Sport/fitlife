namespace FitLife.Health;

/// <summary>
/// "Today" in FitLife is the Danish date (Europe/Copenhagen), not the UTC date (#1295, decided in #1068): between
/// midnight in Denmark and midnight UTC the two differ by a day. The services read it from their injected clock, so a
/// test can set the time.
/// </summary>
public static class DanishDate
{
    // Europe/Copenhagen is the IANA id, which .NET 10 resolves on Linux and on Windows (ICU), as Notification does (#1065).
    private static readonly TimeZoneInfo DanishTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Copenhagen");

    /// <summary>Today's date in Denmark.</summary>
    /// <param name="clock">The clock.</param>
    /// <returns>The Danish date of the clock's current time.</returns>
    public static DateOnly Today(TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        return Of(clock.GetUtcNow());
    }

    /// <summary>The date in Denmark at a moment, whatever offset the moment is written with.</summary>
    /// <param name="moment">The moment.</param>
    /// <returns>The Danish date.</returns>
    public static DateOnly Of(DateTimeOffset moment)
    {
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(moment, DanishTimeZone).DateTime);
    }
}
