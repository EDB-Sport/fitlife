using System.Globalization;

namespace MemberPortal.Web.Components.Pages.Staff;

/// <summary>
/// How the staff pages show a time (issue #740). The portal's shared Danish time formatting (#729, #766) is not on
/// <c>develop</c> yet, so this is the one place it lives until it arrives.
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
}
