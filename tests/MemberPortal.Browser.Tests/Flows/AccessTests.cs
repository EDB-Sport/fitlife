using Microsoft.Playwright;

namespace MemberPortal.Browser.Tests.Flows;

/// <summary>
/// The log-in path in a real browser (#955), where the regressions #892, #893 and #612 showed: a log-in that lands on the
/// front page on the gateway's port, a wrong password that leaves the field empty, a logged-out visit that is sent to
/// <c>/log-ind</c> on the same port, and a log-out that takes the member's links away. The demo Medlem only, no seed.
/// Runs with <c>FITLIFE_BROWSER_TESTS=1</c>; <see cref="BrowserTestFixture"/> skips it in a normal test run.
/// </summary>
[TestFixture]
public sealed class AccessTests : TracedPageTest
{
    // The demo Medlem from .env.example, the one the compose stack seeds (#237); a stack with another password sets
    // FITLIFE_MEDLEM_PASSWORD
    private const string MedlemEmail = "medlem@fitlife.example";
    private const string DefaultMedlemPassword = "change-me-demo-medlem";

    // AccountTexts.WrongLogIn, the sentence a wrong password gets
    private const string WrongLogInSentence = "Forkert e-mail eller adgangskode.";

    // The gateway's scheme, host and port, e.g. http://localhost:8080: every redirect must keep the port (#893)
    private static string Origin => BrowserTestGate.BaseAddress.GetLeftPart(UriPartial.Authority);

    private static string MedlemPassword => BrowserTestGate.Value("FITLIFE_MEDLEM_PASSWORD") ?? DefaultMedlemPassword;

    /// <summary>A correct log-in lands on the front page, on the gateway's port.</summary>
    /// <returns>A task that completes when the front page shows.</returns>
    [Test]
    public async Task LogIn_WithTheRightPassword_LandsOnTheFrontPageOnTheGatewaysPort()
    {
        // Act
        await LogInAsync(MedlemEmail, MedlemPassword).ConfigureAwait(false);

        // Assert
        await Expect(NavLink("Mine bookinger")).ToBeVisibleAsync().ConfigureAwait(false);
        await Expect(Page).ToHaveURLAsync($"{Origin}/").ConfigureAwait(false);
        Assert.That(Page.Url, Is.EqualTo($"{Origin}/"), "the log-in lands on the front page, on the gateway's port");
    }

    /// <summary>A wrong password shows a sentence, and the password field is empty again (#612).</summary>
    /// <returns>A task that completes when the sentence shows.</returns>
    [Test]
    public async Task LogIn_WithAWrongPassword_ShowsASentenceAndEmptiesThePassword()
    {
        // Act
        await LogInAsync(MedlemEmail, "not-the-password").ConfigureAwait(false);

        // Assert
        await Expect(Page.GetByText(WrongLogInSentence)).ToBeVisibleAsync().ConfigureAwait(false);
        await Expect(Page.GetByLabel("Adgangskode")).ToHaveValueAsync(string.Empty).ConfigureAwait(false);
        await Expect(NavLink("Mine bookinger")).ToHaveCountAsync(0).ConfigureAwait(false);
        Assert.That(await Page.GetByLabel("Adgangskode").InputValueAsync().ConfigureAwait(false), Is.Empty, "the wrong password is not shown again");
    }

    /// <summary>A logged-out visit to a member's page is sent to the log-in, on the gateway's port (#893).</summary>
    /// <returns>A task that completes when the log-in page shows.</returns>
    [Test]
    public async Task MineBookinger_WhenLoggedOut_RedirectsToLogIndOnTheGatewaysPort()
    {
        // Act
        await Page.GotoAsync($"{Origin}/mine-bookinger").ConfigureAwait(false);

        // Assert
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Log ind", Exact = true })).ToBeVisibleAsync().ConfigureAwait(false);
        Assert.That(Page.Url, Does.StartWith($"{Origin}/log-ind?ReturnUrl="), "the redirect keeps the gateway's port and the way back");
    }

    /// <summary>Log ud takes the member's links away.</summary>
    /// <returns>A task that completes when the link is gone.</returns>
    [Test]
    public async Task LogUd_AfterALogIn_RemovesMineBookinger()
    {
        // Arrange
        await LogInAsync(MedlemEmail, MedlemPassword).ConfigureAwait(false);
        await Expect(NavLink("Mine bookinger")).ToBeVisibleAsync().ConfigureAwait(false);

        // Act
        await Page.GetByRole(AriaRole.Button, new() { Name = "Log ud", Exact = true }).ClickAsync().ConfigureAwait(false);

        // Assert
        await Expect(Page.GetByRole(AriaRole.Link, new() { Name = "Log ind", Exact = true })).ToBeVisibleAsync().ConfigureAwait(false);
        await Expect(NavLink("Mine bookinger")).ToHaveCountAsync(0).ConfigureAwait(false);
        Assert.That(await NavLink("Mine bookinger").CountAsync().ConfigureAwait(false), Is.Zero, "the member's links are gone after Log ud");
    }

    // Fills in /log-ind and posts it; the caller checks where it landed
    private async Task LogInAsync(string email, string password)
    {
        await Page.GotoAsync($"{Origin}/log-ind").ConfigureAwait(false);
        await Page.GetByLabel("E-mail").FillAsync(email).ConfigureAwait(false);
        await Page.GetByLabel("Adgangskode").FillAsync(password).ConfigureAwait(false);
        await Page.GetByRole(AriaRole.Button, new() { Name = "Log ind", Exact = true }).ClickAsync().ConfigureAwait(false);
    }

    // A link in the main menu, by its name: the role locator the portal rewrite keeps
    private ILocator NavLink(string name)
    {
        return Page.GetByRole(AriaRole.Navigation, new() { Name = "Hovedmenu" }).GetByRole(AriaRole.Link, new() { Name = name, Exact = true });
    }
}
