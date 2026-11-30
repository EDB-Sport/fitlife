using FitLife.Authentication;

namespace MemberPortal.Web.DevTools;

/// <summary>A demo account the status page can log in as (#718): one of the accounts IdentityService seeds (#237).</summary>
/// <param name="Role">The account's role, as its button names it.</param>
/// <param name="Email">The e-mail address IdentityService's <c>DemoAccountSeeder</c> gives the account.</param>
/// <param name="PasswordKey">The portal's setting with the password. It starts with <c>DevTools:</c>, so <c>tools/ci/devtools-guard.sh</c> keeps it out of Azure.</param>
public sealed record DemoAccount(string Role, string Email, string PasswordKey)
{
    /// <summary>One account per role, in the order of the buttons.</summary>
    public static IReadOnlyList<DemoAccount> All { get; } =
    [
        new(FitLifeRoles.Medlem, "medlem@fitlife.example", "DevTools:DemoMedlemPassword"),
        new(FitLifeRoles.Traener, "traener@fitlife.example", "DevTools:DemoTraenerPassword"),
        new(FitLifeRoles.Admin, "admin@fitlife.example", "DevTools:DemoAdminPassword"),
    ];
}
