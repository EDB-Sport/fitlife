using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace MemberPortal.Browser.Tests.Support;

/// <summary>
/// The one log-in the browser flows share (#1179), so a change to <c>/log-ind</c> (#970) is made here once. It fills the
/// form by label, clicks the button by role, waits for "Log ud" and checks that the page is still on the gateway's scheme,
/// host and port, e.g. <c>http://localhost:8080</c>: a redirect that drops the port fails here (#893).
/// </summary>
internal static class BrowserLogIn
{
    /// <summary>Logs in at <c>/log-ind</c> on <see cref="BrowserTestGate.BaseAddress"/> and waits until the account is logged in.</summary>
    /// <param name="page">The page to log in on.</param>
    /// <param name="email">The account's e-mail.</param>
    /// <param name="password">The account's password.</param>
    /// <returns>A task that completes when "Log ud" shows on the gateway's origin.</returns>
    public static async Task LogInAsync(IPage page, string email, string password)
    {
        await SendLogInFormAsync(page, email, password).ConfigureAwait(false);
        await Assertions.Expect(page.GetByRole(AriaRole.Button, new() { Name = "Log ud", Exact = true })).ToBeVisibleAsync().ConfigureAwait(false);
        await Assertions.Expect(page).ToHaveURLAsync(OnTheGateway(BrowserTestGate.BaseAddress)).ConfigureAwait(false);
    }

    /// <summary>Fills in <c>/log-ind</c> and posts it, without waiting: for a log-in that is meant to fail.</summary>
    /// <param name="page">The page to log in on.</param>
    /// <param name="email">The e-mail to fill in.</param>
    /// <param name="password">The password to fill in.</param>
    /// <returns>A task that completes when "Log ind" is clicked.</returns>
    public static async Task SendLogInFormAsync(IPage page, string email, string password)
    {
        await page.GotoAsync(new Uri(BrowserTestGate.BaseAddress, "/log-ind").ToString()).ConfigureAwait(false);
        await page.GetByLabel("E-mail").FillAsync(email).ConfigureAwait(false);
        await page.GetByLabel("Adgangskode").FillAsync(password).ConfigureAwait(false);
        await page.GetByRole(AriaRole.Button, new() { Name = "Log ind", Exact = true }).ClickAsync().ConfigureAwait(false);
    }

    /// <summary>Any page on the gateway's scheme, host and port: the URL starts with the origin and a <c>/</c>.</summary>
    /// <param name="gateway">The gateway's address.</param>
    /// <returns>The pattern the page's URL must match.</returns>
    internal static Regex OnTheGateway(Uri gateway)
    {
        string origin = gateway.GetLeftPart(UriPartial.Authority);
        return new Regex($"^{Regex.Escape(origin)}/", RegexOptions.None, TimeSpan.FromSeconds(1));
    }
}
