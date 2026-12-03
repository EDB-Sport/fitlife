using MemberPortal.Browser.Tests.Support;
using Microsoft.Playwright;

namespace MemberPortal.Browser.Tests.Flows;

/// <summary>
/// The Admin's role change in a real browser (#960): at <c>/admin/konti</c> the demo Admin gives a fresh account the
/// Træner role with the row's "Giv træner" form and sees it in the account's row, then takes it away with
/// "Fjern træner" and sees it gone. The account is registered for the run alone, with a unique e-mail address, so a
/// failed run leaves nothing a rerun meets. Runs with <c>FITLIFE_BROWSER_TESTS=1</c>;
/// <see cref="BrowserTestFixture"/> skips it in a normal test run.
/// </summary>
[TestFixture]
public sealed class AdminGivesAndTakesTraenerTests : TracedPageTest
{
    // The demo Admin from .env.example, the one the compose stack seeds (#237); a stack with another password sets
    // FITLIFE_ADMIN_PASSWORD
    private const string AdminEmail = "admin@fitlife.example";
    private const string DefaultAdminPassword = "change-me-demo-admin";

    // Accounts.razor's row labels, each followed by the account in visually hidden text
    private const string GiveText = "Giv træner";
    private const string TakeText = "Fjern træner";

    // The roles the fresh account holds before and after the round trip (Account.Create gives Medlem)
    private const string MedlemRoles = "Medlem";
    private const string TraenerRoles = "Medlem, Træner";

    private static string Origin => BrowserTestGate.BaseAddress.GetLeftPart(UriPartial.Authority);

    private static string AdminPassword => BrowserTestGate.Value("FITLIFE_ADMIN_PASSWORD") ?? DefaultAdminPassword;

    /// <summary>The Admin gives a fresh account Træner at the accounts page and takes it away, seeing each change.</summary>
    /// <returns>A task that completes when both changes show.</returns>
    [Test]
    public async Task Admin_GivesAndTakesTheTraenerRole_SeesEachChange()
    {
        // Arrange: an account of the run's own, with Medlem only, and the Admin logged in at the accounts page
        using var seed = new ApiSeed(BrowserTestGate.BaseAddress);
        SeededMember account = await seed.RegisterAccountAsync().ConfigureAwait(false);
        await LogInAsync(AdminEmail, AdminPassword).ConfigureAwait(false);
        await Page.GotoAsync($"{Origin}/admin/konti").ConfigureAwait(false);
        ILocator row = AccountRow(account.Email);
        await Expect(row).ToBeVisibleAsync().ConfigureAwait(false);
        await Expect(RolesCell(row)).ToHaveTextAsync(MedlemRoles).ConfigureAwait(false);

        // Act: Giv træner
        await RowButton(row, GiveText, account.Email).ClickAsync().ConfigureAwait(false);

        // Assert: the confirmation, the role in the row, and the gateway's port
        await Expect(Status($"{account.Email} er nu træner.")).ToBeVisibleAsync().ConfigureAwait(false);
        await Expect(RolesCell(row)).ToHaveTextAsync(TraenerRoles).ConfigureAwait(false);
        Assert.That(Page.Url, Is.EqualTo($"{Origin}/admin/konti"), "giving the role keeps the accounts page on the gateway's port");

        // Act: Fjern træner
        await RowButton(row, TakeText, account.Email).ClickAsync().ConfigureAwait(false);

        // Assert: the confirmation, the role gone, and the gateway's port
        await Expect(Status($"{account.Email} er ikke længere træner.")).ToBeVisibleAsync().ConfigureAwait(false);
        await Expect(RolesCell(row)).ToHaveTextAsync(MedlemRoles).ConfigureAwait(false);
        Assert.That(Page.Url, Is.EqualTo($"{Origin}/admin/konti"), "taking the role keeps the accounts page on the gateway's port");
    }

    // The account's row in the page's table, by the e-mail address the run registered
    private ILocator AccountRow(string email)
    {
        return Page.GetByRole(AriaRole.Row).Filter(new() { HasText = email });
    }

    // The account's roles: the row's second cell, after the e-mail address
    private static ILocator RolesCell(ILocator row)
    {
        return row.GetByRole(AriaRole.Cell).Nth(1);
    }

    // The row's action, its visible text followed by the visually hidden account it acts on
    private static ILocator RowButton(ILocator row, string text, string email)
    {
        return row.GetByRole(AriaRole.Button, new() { Name = $"{text} {email}", Exact = true });
    }

    // The page's success answer: an Alert with role=status, which the action's sentence follows
    private ILocator Status(string sentence)
    {
        return Page.GetByRole(AriaRole.Status).Filter(new() { HasText = sentence });
    }

    // Fills in /log-ind and waits for the logged-in menu
    private async Task LogInAsync(string email, string password)
    {
        await Page.GotoAsync($"{Origin}/log-ind").ConfigureAwait(false);
        await Page.GetByLabel("E-mail").FillAsync(email).ConfigureAwait(false);
        await Page.GetByLabel("Adgangskode").FillAsync(password).ConfigureAwait(false);
        await Page.GetByRole(AriaRole.Button, new() { Name = "Log ind", Exact = true }).ClickAsync().ConfigureAwait(false);
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Log ud", Exact = true })).ToBeVisibleAsync().ConfigureAwait(false);
    }
}
