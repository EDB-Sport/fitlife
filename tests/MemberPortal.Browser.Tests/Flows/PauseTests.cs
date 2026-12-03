using System.Globalization;
using MemberPortal.Browser.Tests.Support;
using Microsoft.Playwright;

namespace MemberPortal.Browser.Tests.Flows;

/// <summary>
/// Pause and end the pause at <c>/mit-medlemskab</c> in a real browser (#958): the pause form is an <c>EditForm</c> with
/// two dates, the form most fragile to its field names (#892). A fresh member from <see cref="ApiSeed"/>, so a rerun never
/// meets a pause a failed run left; the flow still ends the pause in a <c>finally</c>.
/// Runs with <c>FITLIFE_BROWSER_TESTS=1</c>; <see cref="BrowserTestFixture"/> skips it in a normal test run.
/// </summary>
[TestFixture]
public sealed class PauseTests : TracedPageTest
{
    // MembershipTexts.Paused and MembershipTexts.PauseEnded
    private const string PausedSentence = "Dit medlemskab er sat på pause.";
    private const string PauseEndedSentence = "Din pause er afsluttet.";

    private static string Origin => BrowserTestGate.BaseAddress.GetLeftPart(UriPartial.Authority);

    /// <summary>Sæt på pause for one month shows the pause period; Afslut pause takes it away again.</summary>
    /// <returns>A task that completes when the pause is ended.</returns>
    [Test]
    public async Task PauseAndEndPause_AtMitMedlemskab_ShowsThePausePeriodAndTakesItAway()
    {
        using var seed = new ApiSeed(BrowserTestGate.BaseAddress);
        SeededMember member = await seed.RegisterMemberAsync().ConfigureAwait(false);

        // A pause covers whole months, from next month at the earliest (#1108): all of next month
        var today = DateOnly.FromDateTime(TimeProvider.System.GetUtcNow().UtcDateTime);
        DateOnly from = new DateOnly(today.Year, today.Month, 1).AddMonths(1);
        DateOnly to = from.AddMonths(1).AddDays(-1);
        string period = $"Pause fra {Day(from)} til {Day(to)}";
        try
        {
            // Arrange
            await LogInAsync(member).ConfigureAwait(false);
            await Page.GotoAsync($"{Origin}/mit-medlemskab").ConfigureAwait(false);

            // Act: Sæt på pause
            await Page.GetByLabel("Pause fra måned").SelectOptionAsync(from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ConfigureAwait(false);
            await Page.GetByLabel("Antal måneder").FillAsync("1").ConfigureAwait(false);
            await Page.GetByRole(AriaRole.Button, new() { Name = "Sæt på pause", Exact = true }).ClickAsync().ConfigureAwait(false);

            // Assert: the paused state
            await Expect(Page.GetByText(PausedSentence)).ToBeVisibleAsync().ConfigureAwait(false);
            await Expect(Page.GetByText(period)).ToBeVisibleAsync().ConfigureAwait(false);

            // Act: Afslut pause
            await EndPauseButton().ClickAsync().ConfigureAwait(false);

            // Assert: active again, with no pause period
            await Expect(Page.GetByText(PauseEndedSentence)).ToBeVisibleAsync().ConfigureAwait(false);
            await Expect(Page.GetByText(period)).ToHaveCountAsync(0).ConfigureAwait(false);
            Assert.That(await EndPauseButton().CountAsync().ConfigureAwait(false), Is.Zero, "nothing is left to end");
        }
        finally
        {
            // A failed run ends the pause it set, so the account stays usable
            if (await EndPauseButton().CountAsync().ConfigureAwait(false) > 0)
            {
                await EndPauseButton().ClickAsync().ConfigureAwait(false);
            }
        }
    }

    // Day as the page shows it (MyMembership.Day)
    private static string Day(DateOnly day)
    {
        return day.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture);
    }

    private ILocator EndPauseButton()
    {
        return Page.GetByRole(AriaRole.Button, new() { Name = "Afslut pause", Exact = true });
    }

    // Fills in /log-ind and waits for the logged-in menu
    private async Task LogInAsync(SeededMember member)
    {
        await Page.GotoAsync($"{Origin}/log-ind").ConfigureAwait(false);
        await Page.GetByLabel("E-mail").FillAsync(member.Email).ConfigureAwait(false);
        await Page.GetByLabel("Adgangskode").FillAsync(member.Password).ConfigureAwait(false);
        await Page.GetByRole(AriaRole.Button, new() { Name = "Log ind", Exact = true }).ClickAsync().ConfigureAwait(false);
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Log ud", Exact = true })).ToBeVisibleAsync().ConfigureAwait(false);
    }
}
