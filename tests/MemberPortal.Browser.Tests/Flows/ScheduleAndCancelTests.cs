using System.Globalization;
using Microsoft.Playwright;

namespace MemberPortal.Browser.Tests.Flows;

/// <summary>
/// A Træner schedules a class session at <c>/personale/hold</c> and cancels it ("Aflys"), and a Medlem sees each step at
/// <c>/hold</c> (#957; "Planlæg hold" was dead after #892). The demo Træner and Medlem, each in a browser context of its
/// own. The instructor name is unique per run, so the flow finds its own row and runs again on the same stack; a failed
/// run cancels the class session it scheduled in a <c>finally</c>.
/// Runs with <c>FITLIFE_BROWSER_TESTS=1</c>; <see cref="BrowserTestFixture"/> skips it in a normal test run.
/// </summary>
[TestFixture]
public sealed class ScheduleAndCancelTests : TracedPageTest
{
    // The demo accounts from .env.example, the ones the compose stack seeds (#237); a stack with other passwords sets
    // FITLIFE_TRAENER_PASSWORD and FITLIFE_MEDLEM_PASSWORD
    private const string TraenerEmail = "traener@fitlife.example";
    private const string DefaultTraenerPassword = "change-me-demo-traener";
    private const string MedlemEmail = "medlem@fitlife.example";
    private const string DefaultMedlemPassword = "change-me-demo-medlem";

    // StaffTexts.Scheduled, StaffTexts.Cancelled and the cancelled row's word (ClassSessionRow.CancelledText)
    private const string ScheduledSentence = "Holdet er planlagt.";
    private const string CancelledSentence = "Holdet er aflyst.";
    private const string CancelledWord = "Aflyst";

    private static string Origin => BrowserTestGate.BaseAddress.GetLeftPart(UriPartial.Authority);

    /// <summary>Planlæg hold, then Aflys: the Medlem can book the class session, then sees it cancelled.</summary>
    /// <returns>A task that completes when the Medlem sees the cancelled class session.</returns>
    [Test]
    public async Task ScheduleAndCancel_AsTraener_TheMedlemSeesEachStep()
    {
        // A week ahead, at an hour the demo seed never uses, and an instructor name no other run has
        string instructor = $"Browser Test {Guid.NewGuid():N}"[..21];
        DateTime startsAt = TimeProvider.System.GetLocalNow().Date.AddDays(7).AddHours(4).AddMinutes(23);
        IPage traener = Page;
        await using IBrowserContext medlemContext = await Browser.NewContextAsync().ConfigureAwait(false);
        IPage medlem = await medlemContext.NewPageAsync().ConfigureAwait(false);
        bool cancelled = false;
        try
        {
            // Act: the Træner schedules it
            await LogInAsync(traener, TraenerEmail, BrowserTestGate.Value("FITLIFE_TRAENER_PASSWORD") ?? DefaultTraenerPassword).ConfigureAwait(false);
            await traener.GotoAsync($"{Origin}/personale/hold").ConfigureAwait(false);
            await traener.GetByLabel("Center", new() { Exact = true }).SelectOptionAsync(new SelectOptionValue { Index = 1 }).ConfigureAwait(false);
            await traener.GetByLabel("Holdtype", new() { Exact = true }).SelectOptionAsync(new SelectOptionValue { Index = 1 }).ConfigureAwait(false);
            await traener.GetByLabel("Instruktør", new() { Exact = true }).FillAsync(instructor).ConfigureAwait(false);
            await traener.GetByLabel("Starttid", new() { Exact = true }).FillAsync(startsAt.ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture)).ConfigureAwait(false);
            await traener.GetByLabel("Varighed (minutter)", new() { Exact = true }).FillAsync("60").ConfigureAwait(false);
            await traener.GetByLabel("Pladser", new() { Exact = true }).FillAsync("10").ConfigureAwait(false);
            await traener.GetByRole(AriaRole.Button, new() { Name = "Planlæg hold", Exact = true }).ClickAsync().ConfigureAwait(false);
            await Expect(traener.GetByText(ScheduledSentence)).ToBeVisibleAsync().ConfigureAwait(false);

            // Assert: the Medlem sees it at /hold, bookable
            await LogInAsync(medlem, MedlemEmail, BrowserTestGate.Value("FITLIFE_MEDLEM_PASSWORD") ?? DefaultMedlemPassword).ConfigureAwait(false);
            await medlem.GotoAsync($"{Origin}/hold").ConfigureAwait(false);
            await Expect(Row(medlem, instructor).GetByRole(AriaRole.Button, new() { Name = "Tilmeld" })).ToBeVisibleAsync().ConfigureAwait(false);

            // Act: the Træner cancels it
            await traener.GotoAsync($"{Origin}/personale/hold").ConfigureAwait(false);
            await Row(traener, instructor).GetByRole(AriaRole.Button, new() { Name = "Aflys" }).ClickAsync().ConfigureAwait(false);
            await Expect(traener.GetByText(CancelledSentence)).ToBeVisibleAsync().ConfigureAwait(false);
            cancelled = true;

            // Assert: for the Medlem it is cancelled, and can't be booked
            await medlem.ReloadAsync().ConfigureAwait(false);
            ILocator row = Row(medlem, instructor);
            await Expect(row.GetByText(CancelledWord, new() { Exact = true })).ToBeVisibleAsync().ConfigureAwait(false);
            await Expect(row.GetByRole(AriaRole.Button, new() { Name = "Tilmeld" })).ToHaveCountAsync(0).ConfigureAwait(false);
            Assert.That(await row.GetByRole(AriaRole.Button, new() { Name = "Tilmeld" }).CountAsync().ConfigureAwait(false), Is.Zero, "a cancelled class session can't be booked");
        }
        finally
        {
            // A failed run cancels the class session it scheduled, so the stack's schedule stays clean
            if (!cancelled)
            {
                await traener.GotoAsync($"{Origin}/personale/hold").ConfigureAwait(false);
                ILocator cancel = Row(traener, instructor).GetByRole(AriaRole.Button, new() { Name = "Aflys" });
                if (await cancel.CountAsync().ConfigureAwait(false) > 0)
                {
                    await cancel.ClickAsync().ConfigureAwait(false);
                }
            }
        }
    }

    // The row of the class session this run scheduled, by its unique instructor name
    private static ILocator Row(IPage page, string instructor)
    {
        return page.GetByRole(AriaRole.Row).Filter(new() { HasText = instructor });
    }

    // Fills in /log-ind and waits for the logged-in menu
    private static async Task LogInAsync(IPage page, string email, string password)
    {
        await page.GotoAsync($"{Origin}/log-ind").ConfigureAwait(false);
        await page.GetByLabel("E-mail").FillAsync(email).ConfigureAwait(false);
        await page.GetByLabel("Adgangskode").FillAsync(password).ConfigureAwait(false);
        await page.GetByRole(AriaRole.Button, new() { Name = "Log ind", Exact = true }).ClickAsync().ConfigureAwait(false);
        await Assertions.Expect(page.GetByRole(AriaRole.Button, new() { Name = "Log ud", Exact = true })).ToBeVisibleAsync().ConfigureAwait(false);
    }
}
