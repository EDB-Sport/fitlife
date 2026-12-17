using FitLife.Health;

namespace MemberPortal.Web.Components.Shared;

/// <summary>
/// The one place the portal turns a service's time into Danish time and back (#1336, decided on #1068). The services send
/// UTC; every time a page shows is the Danish clock (Europe/Copenhagen), and a time entered on a staff page is read as one.
/// </summary>
public static class DanishTime
{
    // The IANA id, which .NET resolves on Linux (the runtime image has tzdata) and on Windows (ICU)
    private static readonly TimeZoneInfo Denmark = TimeZoneInfo.FindSystemTimeZoneById("Europe/Copenhagen");

    /// <summary>The Danish clock at a moment, whatever offset the service sent it with.</summary>
    /// <param name="moment">The moment.</param>
    /// <returns>The Danish date and time, with no offset.</returns>
    public static DateTime Of(DateTimeOffset moment)
    {
        return TimeZoneInfo.ConvertTime(moment, Denmark).DateTime;
    }

    /// <summary>A date and time entered on a page, which has no offset, as the moment it is in Denmark.</summary>
    /// <param name="entered">The entered date and time.</param>
    /// <returns>The moment, with Denmark's offset that day.</returns>
    public static DateTimeOffset FromEntered(DateTime entered)
    {
        return DanishDate.At(DateOnly.FromDateTime(entered), TimeOnly.FromDateTime(entered));
    }
}
