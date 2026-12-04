using Microsoft.Playwright;

namespace MemberPortal.Browser.Tests.Flows;

/// <summary>
/// The local status page (#963): with the DevTools setting on, which the compose stack turns on (#713), <c>/status</c>
/// shows every service as up. The page reads each service's <c>/health</c> over the compose network (#714), so this is
/// the one check of the addresses in <c>DevTools:HealthUrls</c>: the smoke collection asks through the gateway, and the
/// integration tests use their own addresses. Runs with <c>FITLIFE_BROWSER_TESTS=1</c>;
/// <see cref="BrowserTestFixture"/> skips it in a normal test run.
/// </summary>
[TestFixture]
public sealed class StatusPageTests : TracedPageTest
{
    // One row per key in deploy/compose/services.yml's DevTools:HealthUrls (#714); Training is training-svc (#1109)
    private static readonly string[] Services =
    [
        "Booking",
        "Gateway",
        "Identity",
        "McpServer",
        "MemberPortal",
        "Membership",
        "Notification",
        "Training",
    ];

    // The gateway's scheme, host and port, e.g. http://localhost:8080: the page must stay on it (#893)
    private static string Origin => BrowserTestGate.BaseAddress.GetLeftPart(UriPartial.Authority);

    /// <summary>Every service's row says oppe, and the page is on /status on the gateway's port.</summary>
    /// <returns>A task that completes when every row is checked.</returns>
    [Test]
    public async Task StatusPage_WithDevToolsOn_ShowsEveryServiceUp()
    {
        // Act
        await Page.GotoAsync($"{Origin}/status").ConfigureAwait(false);

        // Assert: the page, then one row per service
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Systemstatus", Exact = true, Level = 1 })).ToBeVisibleAsync().ConfigureAwait(false);
        foreach (string service in Services)
        {
            ILocator row = Row(service);
            await Expect(row).ToHaveCountAsync(1).ConfigureAwait(false);
            await Expect(row.GetByText("oppe", new() { Exact = true })).ToBeVisibleAsync().ConfigureAwait(false);
            await Expect(row.GetByText("nede", new() { Exact = true })).ToHaveCountAsync(0).ConfigureAwait(false);
        }

        Assert.That(Page.Url, Is.EqualTo($"{Origin}/status"), "the status page stays on /status, on the gateway's port");
    }

    // The table row whose row header is the service's name, a role locator (#940)
    private ILocator Row(string service)
    {
        return Page.GetByRole(AriaRole.Row).Filter(new() { Has = Page.GetByRole(AriaRole.Rowheader, new() { Name = service, Exact = true }) });
    }
}
