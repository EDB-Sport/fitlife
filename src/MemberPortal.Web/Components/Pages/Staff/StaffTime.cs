using System.Globalization;

namespace MemberPortal.Web.Components.Pages.Staff;

/// <summary>
/// The staff pages' times in one place (#739, #740). Like <c>/hold</c>, a time is shown and entered as Booking's own
/// offset (UTC), with no time zone conversion: the runtime image has no culture or time zone data.
/// </summary>
public static class StaffTime
{
    /// <summary>The time as <c>dd-MM-yyyy HH:mm</c>. InvariantCulture, because the runtime image has no culture data.</summary>
    /// <param name="time">The time to show, as the service sends it.</param>
    /// <returns>The time in Danish order.</returns>
    public static string InDanish(DateTimeOffset time)
    {
        return time.ToString("dd-MM-yyyy HH:mm", CultureInfo.InvariantCulture);
    }

    /// <summary>A class session's start as the list shows it, <c>dd-MM-yyyy HH:mm</c>.</summary>
    /// <param name="start">Booking's start time.</param>
    /// <returns>The text.</returns>
    public static string Show(DateTimeOffset start)
    {
        return InDanish(start);
    }

    /// <summary>A class session's start as a <c>datetime-local</c> input's value, <c>yyyy-MM-ddTHH:mm</c>.</summary>
    /// <param name="start">Booking's start time.</param>
    /// <returns>The value.</returns>
    public static string ForInput(DateTimeOffset start)
    {
        return start.ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture);
    }

    /// <summary>A time from a <c>datetime-local</c> input, which has no offset, as the time Booking is sent.</summary>
    /// <param name="entered">The entered date and time.</param>
    /// <returns>The same clock time at offset zero.</returns>
    public static DateTimeOffset ToBooking(DateTime entered)
    {
        return new DateTimeOffset(DateTime.SpecifyKind(entered, DateTimeKind.Unspecified), TimeSpan.Zero);
    }
}
