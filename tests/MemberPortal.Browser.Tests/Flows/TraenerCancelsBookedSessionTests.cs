using MemberPortal.Browser.Tests.Support;
using Microsoft.Playwright;

namespace MemberPortal.Browser.Tests.Flows;

/// <summary>
/// A Træner cancels a class session a Medlem booked, and the Medlem sees it at <c>/mine-bookinger</c> (#964). The
/// member and its booking are seeded through the API (#937): <see cref="ApiSeed"/> schedules a class session,
/// registers a fresh member and reserves its seat, so the browser does only the two roles' steps. The demo Træner and
/// the fresh member each get a browser context of their own. The instructor name is unique per run, so the flow finds
/// its own row and runs again on the same stack; a failed run cancels what it created in a <c>finally</c>.
/// Runs with <c>FITLIFE_BROWSER_TESTS=1</c>; <see cref="BrowserTestFixture"/> skips it in a normal test run.
/// </summary>
[TestFixture]
public sealed class TraenerCancelsBookedSessionTests : TracedPageTest
{
    // The demo account from .env.example, the one the compose stack seeds (#237); a stack with another password sets
    // FITLIFE_TRAENER_PASSWORD
    private const string TraenerEmail = "traener@fitlife.example";
    private const string DefaultTraenerPassword = "change-me-demo-traener";

    // StaffTexts.Cancelled and MyReservations.NoReservationsSentence
    private const string CancelledSentence = "Holdet er aflyst.";
    private const string NoReservationsSentence = "Du har ingen bookinger.";

    private static string Origin => BrowserTestGate.BaseAddress.GetLeftPart(UriPartial.Authority);

    /// <summary>
    /// The member books through the API and has the reservation at <c>/mine-bookinger</c>; the Træner cancels the class
    /// session at <c>/personale/hold</c>; after a reload the member sees the reservation gone.
    /// </summary>
    /// <returns>A task that completes when the member sees the reservation gone.</returns>
    [Test]
    public async Task TraenerCancels_TheClassSessionTheMemberBooked_TheMemberSeesTheReservationGone()
    {
        using var seed = new ApiSeed(BrowserTestGate.BaseAddress);
        SeededClassSession? classSession = null;
        bool cancelled = false;
        IPage member = Page;
        await using IBrowserContext traenerContext = await Browser.NewContextAsync().ConfigureAwait(false);
        IPage traener = await traenerContext.NewPageAsync().ConfigureAwait(false);
        try
        {
            // Arrange: the class session and the member's booking, over the API, so the browser only does the steps under test
            classSession = await seed.ScheduleClassSessionAsync().ConfigureAwait(false);
            SeededMember account = await seed.RegisterMemberAsync().ConfigureAwait(false);
            await seed.ReserveSeatAsync(classSession.Id).ConfigureAwait(false);

            // Act: the member logs in and sees the reservation at /mine-bookinger
            await LogInAsync(member, account.Email, account.Password).ConfigureAwait(false);
            await member.GotoAsync($"{Origin}/mine-bookinger").ConfigureAwait(false);
            Assert.That(member.Url, Is.EqualTo($"{Origin}/mine-bookinger"), "the page keeps the gateway's port");
            ILocator reservation = Reservation(member, classSession);
            await Expect(reservation).ToHaveCountAsync(1).ConfigureAwait(false);
            Assert.That(await reservation.InnerTextAsync().ConfigureAwait(false), Does.Contain(classSession.ClassTypeName).And.Contain(classSession.CenterName), "the reservation is the class session the test scheduled and booked");

            // Act: the Træner cancels the class session at /personale/hold
            await LogInAsync(traener, TraenerEmail, BrowserTestGate.Value("FITLIFE_TRAENER_PASSWORD") ?? DefaultTraenerPassword).ConfigureAwait(false);
            await traener.GotoAsync($"{Origin}/personale/hold").ConfigureAwait(false);
            Assert.That(traener.Url, Is.EqualTo($"{Origin}/personale/hold"), "the page keeps the gateway's port");
            await Row(traener, classSession.InstructorName).GetByRole(AriaRole.Button, new() { Name = "Aflys" }).ClickAsync().ConfigureAwait(false);
            await Expect(traener.GetByText(CancelledSentence)).ToBeVisibleAsync().ConfigureAwait(false);
            cancelled = true;

            // Assert: after a reload the member sees the reservation gone
            await member.ReloadAsync().ConfigureAwait(false);
            await Expect(reservation).ToHaveCountAsync(0).ConfigureAwait(false);
            await Expect(member.GetByText(NoReservationsSentence)).ToBeVisibleAsync().ConfigureAwait(false);
        }
        finally
        {
            // A failed run removes what it created, over the API: the reservation first, then the class session
            if (classSession is not null && !cancelled)
            {
                await seed.CancelReservationQuietlyAsync(classSession.Id).ConfigureAwait(false);
                await seed.CancelClassSessionQuietlyAsync(classSession.Id).ConfigureAwait(false);
            }
        }
    }

    // The member's reservation: its list item names the class type and the centre, and a fresh member has only this one
    private static ILocator Reservation(IPage page, SeededClassSession classSession)
    {
        return page.GetByRole(AriaRole.Listitem)
            .Filter(new() { HasText = classSession.ClassTypeName })
            .Filter(new() { HasText = classSession.CenterName });
    }

    // The row of the class session this run scheduled, by its unique instructor name
    private static ILocator Row(IPage page, string instructor)
    {
        return page.GetByRole(AriaRole.Row).Filter(new() { HasText = instructor });
    }

    // Fills in /log-ind and waits for the logged-in menu, which lands on the front page on the gateway's port
    private static async Task LogInAsync(IPage page, string email, string password)
    {
        await page.GotoAsync($"{Origin}/log-ind").ConfigureAwait(false);
        await page.GetByLabel("E-mail").FillAsync(email).ConfigureAwait(false);
        await page.GetByLabel("Adgangskode").FillAsync(password).ConfigureAwait(false);
        await page.GetByRole(AriaRole.Button, new() { Name = "Log ind", Exact = true }).ClickAsync().ConfigureAwait(false);
        await Assertions.Expect(page.GetByRole(AriaRole.Button, new() { Name = "Log ud", Exact = true })).ToBeVisibleAsync().ConfigureAwait(false);
        Assert.That(page.Url, Is.EqualTo($"{Origin}/"), "the log-in lands on the front page, on the gateway's port");
    }
}
