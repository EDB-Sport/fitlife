using System.Security.Claims;
using FitLife.Authentication;
using MemberPortal.Web.Clients.Booking;

namespace MemberPortal.Web.Components.Pages.Staff;

/// <summary>The logged-in member of staff, as the cookie says (#1143). Only decides what a page shows; Booking decides again on each call.</summary>
/// <param name="AccountId">The account id, or <see langword="null"/> for a cookie without one.</param>
/// <param name="IsAdmin">Whether the account is an Admin.</param>
internal sealed record StaffAccount(string? AccountId, bool IsAdmin)
{
    /// <summary>Reads the cookie's claims.</summary>
    /// <param name="user">The logged-in person.</param>
    /// <returns>The account.</returns>
    public static StaffAccount Of(ClaimsPrincipal user)
    {
        return new StaffAccount(user.FindFirstValue(FitLifeJwt.AccountIdClaim), user.IsInRole(FitLifeRoles.Admin));
    }

    /// <summary>The same rule as Booking's: an Admin any class session, a Træner their own and those without an account.</summary>
    /// <param name="session">The class session.</param>
    /// <returns>Whether the buttons are shown.</returns>
    public bool MayChange(ClassSessionResponse session)
    {
        return IsAdmin || session.InstructorAccountId is null || string.Equals(session.InstructorAccountId, AccountId, StringComparison.Ordinal);
    }
}
