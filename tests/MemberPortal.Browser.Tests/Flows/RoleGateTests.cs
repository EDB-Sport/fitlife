using Microsoft.Playwright;

namespace MemberPortal.Browser.Tests.Flows;

/// <summary>
/// The role gates as a browser sees them (#956), after #896, where a Medlem opening a staff page got an empty 403 page.
/// A Medlem sees the access-denied sentence on the staff and admin pages, never their content; a logged-out visit is sent
/// to <c>/log-ind</c>; a Træner reaches <c>/personale/hold</c> but not the admin page. Who may open what:
/// <c>docs/domain/ACCESS.md</c>. The demo accounts only, no seed.
/// Runs with <c>FITLIFE_BROWSER_TESTS=1</c>; <see cref="BrowserTestFixture"/> skips it in a normal test run.
/// </summary>
[TestFixture]
public sealed class RoleGateTests : TracedPageTest
{
    // The demo accounts from .env.example, the ones the compose stack seeds (#237); a stack with other passwords sets
    // FITLIFE_MEDLEM_PASSWORD and FITLIFE_TRAENER_PASSWORD
    private const string MedlemEmail = "medlem@fitlife.example";
    private const string DefaultMedlemPassword = "change-me-demo-medlem";
    private const string TraenerEmail = "traener@fitlife.example";
    private const string DefaultTraenerPassword = "change-me-demo-traener";

    // AccessDeniedTexts.Sentence, on /ingen-adgang (PortalRoutes.AccessDenied)
    private const string AccessDeniedSentence = "Du har ikke adgang til den side, du prøvede at åbne.";

    // The staff and admin pages (PortalRoutes, StaffClassSessions, NotificationLog), with the heading that shows their content
    private static readonly (string Path, string Heading)[] StaffAndAdminPages =
    [
        ("/personale/hold", "Planlæg hold"),
        ("/personale/beskeder", "Notifikationslog"),
        ("/admin/konti", "Konti"),
    ];

    private static string Origin => BrowserTestGate.BaseAddress.GetLeftPart(UriPartial.Authority);

    /// <summary>A Medlem opening a staff or admin page sees the access-denied sentence, not an empty page or the content.</summary>
    /// <returns>A task that completes when every page is checked.</returns>
    [Test]
    public async Task StaffAndAdminPages_AsMedlem_ShowTheAccessDeniedSentence()
    {
        // Arrange
        await LogInAsync(MedlemEmail, BrowserTestGate.Value("FITLIFE_MEDLEM_PASSWORD") ?? DefaultMedlemPassword).ConfigureAwait(false);

        foreach ((string path, string heading) in StaffAndAdminPages)
        {
            // Act
            await Page.GotoAsync($"{Origin}{path}").ConfigureAwait(false);

            // Assert
            await Expect(Page.GetByText(AccessDeniedSentence)).ToBeVisibleAsync().ConfigureAwait(false);
            await Expect(Heading(heading)).ToHaveCountAsync(0).ConfigureAwait(false);
            Assert.That(Page.Url, Does.StartWith($"{Origin}/ingen-adgang"), $"{path} sends a Medlem to the access-denied page, on the gateway's port");
        }
    }

    /// <summary>A logged-out visit to a staff or admin page is sent to the log-in, on the gateway's port (#893).</summary>
    /// <returns>A task that completes when every page is checked.</returns>
    [Test]
    public async Task StaffAndAdminPages_WhenLoggedOut_RedirectToLogInd()
    {
        foreach ((string path, string heading) in StaffAndAdminPages)
        {
            // Act
            await Page.GotoAsync($"{Origin}{path}").ConfigureAwait(false);

            // Assert
            await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Log ind", Exact = true })).ToBeVisibleAsync().ConfigureAwait(false);
            await Expect(Heading(heading)).ToHaveCountAsync(0).ConfigureAwait(false);
            Assert.That(Page.Url, Does.StartWith($"{Origin}/log-ind?ReturnUrl="), $"{path} sends a logged-out visit to the log-in");
        }
    }

    /// <summary>A Træner reaches the staff page for class sessions, but not the admin page.</summary>
    /// <returns>A task that completes when both pages are checked.</returns>
    [Test]
    public async Task Traener_ReachesPersonaleHoldButNotTheAdminPage()
    {
        // Arrange
        await LogInAsync(TraenerEmail, BrowserTestGate.Value("FITLIFE_TRAENER_PASSWORD") ?? DefaultTraenerPassword).ConfigureAwait(false);

        // Act & Assert: the staff page shows its content
        await Page.GotoAsync($"{Origin}/personale/hold").ConfigureAwait(false);
        await Expect(Heading("Planlæg hold")).ToBeVisibleAsync().ConfigureAwait(false);
        Assert.That(Page.Url, Is.EqualTo($"{Origin}/personale/hold"), "a Træner stays on /personale/hold");

        // Act & Assert: the admin page doesn't
        await Page.GotoAsync($"{Origin}/admin/konti").ConfigureAwait(false);
        await Expect(Page.GetByText(AccessDeniedSentence)).ToBeVisibleAsync().ConfigureAwait(false);
        await Expect(Heading("Konti")).ToHaveCountAsync(0).ConfigureAwait(false);
        Assert.That(Page.Url, Does.StartWith($"{Origin}/ingen-adgang"), "a Træner is sent to the access-denied page from /admin/konti");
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

    // The page's one h1, by its text
    private ILocator Heading(string name)
    {
        return Page.GetByRole(AriaRole.Heading, new() { Name = name, Exact = true, Level = 1 });
    }
}
