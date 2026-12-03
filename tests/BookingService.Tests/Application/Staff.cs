using BookingService.Domain;

namespace BookingService.Tests.Application;

/// <summary>The account a command comes from, in tests that aren't about who may (#1143).</summary>
internal static class Staff
{
    public static StaffAccount Admin { get; } = new("admins-account", IsAdmin: true);
}
