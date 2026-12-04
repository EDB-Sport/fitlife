using Deque.AxeCore.Commons;
using Deque.AxeCore.Playwright;
using Microsoft.Playwright;

namespace MemberPortal.Browser.Tests.Flows;

/// <summary>
/// The accessibility scan (#965): axe-core, with the rule set it ships, against the three main pages — <c>/log-ind</c>
/// while logged out, and <c>/hold</c> and <c>/mine-bookinger</c> as the demo Medlem. One violation fails the scan, and the
/// failure names each rule, its impact and the elements it found, so the page is fixed instead of the rule set weakened.
/// Runs with <c>FITLIFE_BROWSER_TESTS=1</c>; <see cref="BrowserTestFixture"/> skips it in a normal test run.
/// </summary>
[TestFixture]
public sealed class AxeAccessibilityTests : TracedPageTest
{
    // The demo Medlem from .env.example, the one the compose stack seeds (#237); a stack with another password sets
    // FITLIFE_MEDLEM_PASSWORD
    private const string MedlemEmail = "medlem@fitlife.example";
    private const string DefaultMedlemPassword = "change-me-demo-medlem";

    // The gateway's scheme, host and port, e.g. http://localhost:8080: every redirect must keep the port (#893)
    private static string Origin => BrowserTestGate.BaseAddress.GetLeftPart(UriPartial.Authority);

    private static string MedlemPassword => BrowserTestGate.Value("FITLIFE_MEDLEM_PASSWORD") ?? DefaultMedlemPassword;

    /// <summary>The log-in page, logged out, has no axe violation.</summary>
    /// <returns>A task that completes when the page is scanned.</returns>
    [Test]
    public async Task LogInd_LoggedOut_HasNoAxeViolation()
    {
        // Act
        await Page.GotoAsync($"{Origin}/log-ind").ConfigureAwait(false);

        // Assert
        Assert.That(Page.Url, Is.EqualTo($"{Origin}/log-ind"), "the log-in page shows on the gateway's port");
        await AssertNoAxeViolationsAsync("/log-ind").ConfigureAwait(false);
    }

    /// <summary>The class schedule, as the demo Medlem sees it, has no axe violation.</summary>
    /// <returns>A task that completes when the page is scanned.</returns>
    [Test]
    public async Task Hold_AsTheMedlem_HasNoAxeViolation()
    {
        // Arrange
        await LogInAsync().ConfigureAwait(false);

        // Act
        await Page.GotoAsync($"{Origin}/hold").ConfigureAwait(false);

        // Assert
        Assert.That(Page.Url, Is.EqualTo($"{Origin}/hold"), "the class schedule shows on the gateway's port");
        await AssertNoAxeViolationsAsync("/hold").ConfigureAwait(false);
    }

    /// <summary>Mine bookinger, as the demo Medlem sees it, has no axe violation.</summary>
    /// <returns>A task that completes when the page is scanned.</returns>
    [Test]
    public async Task MineBookinger_AsTheMedlem_HasNoAxeViolation()
    {
        // Arrange
        await LogInAsync().ConfigureAwait(false);

        // Act
        await Page.GotoAsync($"{Origin}/mine-bookinger").ConfigureAwait(false);

        // Assert
        Assert.That(Page.Url, Is.EqualTo($"{Origin}/mine-bookinger"), "Mine bookinger shows on the gateway's port");
        await AssertNoAxeViolationsAsync("/mine-bookinger").ConfigureAwait(false);
    }

    // Fills in /log-ind and posts it; the log-in lands on the front page on the gateway's port (#893)
    private async Task LogInAsync()
    {
        await Page.GotoAsync($"{Origin}/log-ind").ConfigureAwait(false);
        await Page.GetByLabel("E-mail").FillAsync(MedlemEmail).ConfigureAwait(false);
        await Page.GetByLabel("Adgangskode").FillAsync(MedlemPassword).ConfigureAwait(false);
        await Page.GetByRole(AriaRole.Button, new() { Name = "Log ind", Exact = true }).ClickAsync().ConfigureAwait(false);
        await Expect(Page).ToHaveURLAsync($"{Origin}/").ConfigureAwait(false);
        Assert.That(Page.Url, Is.EqualTo($"{Origin}/"), "the log-in lands on the front page, on the gateway's port");
    }

    // Runs axe on the page as it is, and fails with every violation's rule, impact and elements
    private async Task AssertNoAxeViolationsAsync(string path)
    {
        AxeResult result = await Page.RunAxe().ConfigureAwait(false);
        List<AxeResultItem> violations = (result.Violations ?? []).ToList();
        if (violations.Count > 0)
        {
            Assert.Fail($"{path} has axe violations:{Environment.NewLine}{Describe(violations)}");
        }
    }

    private static string Describe(IEnumerable<AxeResultItem> violations)
    {
        return string.Join(
            Environment.NewLine,
            violations.Select(violation =>
                $"- {violation.Id} ({violation.Impact}): {violation.Help} [{violation.HelpUrl}]"
                + string.Join(string.Empty, violation.Nodes.Select(node => $"{Environment.NewLine}    {node.Target}: {node.Html}"))));
    }
}
