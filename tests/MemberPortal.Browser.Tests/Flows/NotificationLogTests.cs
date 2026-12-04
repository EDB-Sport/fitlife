using System.Diagnostics;
using System.Globalization;
using MemberPortal.Browser.Tests.Support;
using Microsoft.Playwright;

namespace MemberPortal.Browser.Tests.Flows;

/// <summary>
/// Booking → RabbitMQ → Notification → portal in a real browser (#961): a fresh member books a class session of its own,
/// and the demo Træner, in a browser context of its own, chooses that member at <c>/personale/beskeder</c> (#894) and sees
/// the booking's confirmation. The member also pauses the membership: the demo Admin sees that notification, the Træner
/// doesn't (#1278). An event takes a moment, so staff ask again until it shows, for at most <see cref="EventWait"/>;
/// there is no fixed sleep. The flow removes its reservation and class session afterwards.
/// Runs with <c>FITLIFE_BROWSER_TESTS=1</c>; <see cref="BrowserTestFixture"/> skips it in a normal test run.
/// </summary>
[TestFixture]
public sealed class NotificationLogTests : TracedPageTest
{
    // The demo Træner from .env.example (#237); a stack with another password sets FITLIFE_TRAENER_PASSWORD
    private const string TraenerEmail = "traener@fitlife.example";
    private const string DefaultTraenerPassword = "change-me-demo-traener";

    // The demo Admin from .env.example (#237); a stack with another password sets FITLIFE_ADMIN_PASSWORD
    private const string AdminEmail = "admin@fitlife.example";
    private const string DefaultAdminPassword = "change-me-demo-admin";

    // The start of Notification's text for MembershipPaused (Notification.For), and the page's confirmation of the pause
    private const string PauseNotificationStart = "Dit medlemskab er sat på pause fra";
    private const string PausedSentence = "Dit medlemskab er sat på pause.";

    // Shown when Booking gave the member the seat (ReserveAndCancelTests)
    private const string ReservedSentence = "Du har en plads på holdet.";

    // Notification's text for ReservationMade (Notification.For): its start and its end. The pause may free the seat, and
    // the cancellation's text starts the same way
    private const string ConfirmationStart = "Din booking på holdet den";
    private const string ConfirmationEnd = "er bekræftet.";

    // How long the event may take from Booking to the log: RabbitMQ and the consumer, with CI margin
    private static readonly TimeSpan EventWait = TimeSpan.FromSeconds(30);

    private static string Origin => BrowserTestGate.BaseAddress.GetLeftPart(UriPartial.Authority);

    /// <summary>A member books and pauses; the Admin sees the pause in that member's log, the Træner only the booking.</summary>
    /// <returns>A task that completes when the confirmation shows.</returns>
    [Test]
    public async Task NotificationLog_AfterABookingAndAPause_ShowsATraenerOnlyTheBooking()
    {
        using var seed = new ApiSeed(BrowserTestGate.BaseAddress);
        SeededClassSession? classSession = null;
        await using IBrowserContext staffContext = await Browser.NewContextAsync().ConfigureAwait(false);
        IPage staff = await staffContext.NewPageAsync().ConfigureAwait(false);
        try
        {
            // Arrange: a class session and a fresh member of the run's own
            classSession = await seed.ScheduleClassSessionAsync().ConfigureAwait(false);
            SeededMember member = await seed.RegisterMemberAsync().ConfigureAwait(false);

            // Act: the member books it in the browser
            await LogInAsync(Page, member.Email, member.Password).ConfigureAwait(false);
            await Page.GotoAsync($"{Origin}/hold").ConfigureAwait(false);
            ILocator row = Page.GetByRole(AriaRole.Row).Filter(new() { HasText = classSession.InstructorName });
            await row.GetByRole(AriaRole.Button, new() { Name = "Tilmeld" }).ClickAsync().ConfigureAwait(false);
            await Expect(Page.GetByText(ReservedSentence)).ToBeVisibleAsync().ConfigureAwait(false);

            // Act: the member pauses all of next month (a pause covers whole months, from next month at the earliest, #1108)
            var today = DateOnly.FromDateTime(TimeProvider.System.GetUtcNow().UtcDateTime);
            DateOnly from = new DateOnly(today.Year, today.Month, 1).AddMonths(1);
            await Page.GotoAsync($"{Origin}/mit-medlemskab").ConfigureAwait(false);
            await Page.GetByLabel("Pause fra måned").SelectOptionAsync(from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ConfigureAwait(false);
            await Page.GetByLabel("Antal måneder").FillAsync("1").ConfigureAwait(false);
            await Page.GetByRole(AriaRole.Button, new() { Name = "Sæt på pause", Exact = true }).ClickAsync().ConfigureAwait(false);
            await Expect(Page.GetByText(PausedSentence)).ToBeVisibleAsync().ConfigureAwait(false);

            // Act: the Admin chooses the member in the notification log, and asks until the pause has arrived
            await LogInAsync(staff, AdminEmail, BrowserTestGate.Value("FITLIFE_ADMIN_PASSWORD") ?? DefaultAdminPassword).ConfigureAwait(false);
            ILocator pause = staff.GetByRole(AriaRole.Cell).Filter(new() { HasText = PauseNotificationStart });
            await ShowLogUntilAsync(staff, member.Email, pause).ConfigureAwait(false);

            // Assert: the Admin reads it
            await Expect(pause).ToHaveCountAsync(1).ConfigureAwait(false);

            // Act: the Træner logs in instead, and asks until the booking has arrived
            await staffContext.ClearCookiesAsync().ConfigureAwait(false);
            await LogInAsync(staff, TraenerEmail, BrowserTestGate.Value("FITLIFE_TRAENER_PASSWORD") ?? DefaultTraenerPassword).ConfigureAwait(false);
            ILocator confirmation = staff.GetByRole(AriaRole.Cell).Filter(new() { HasText = ConfirmationStart }).Filter(new() { HasText = ConfirmationEnd });
            await ShowLogUntilAsync(staff, member.Email, confirmation).ConfigureAwait(false);

            // Assert: the booking, and no pause
            await Expect(confirmation.First).ToBeVisibleAsync().ConfigureAwait(false);
            Assert.That(await confirmation.CountAsync().ConfigureAwait(false), Is.EqualTo(1), $"one confirmation of the booking within {EventWait.TotalSeconds} s");
            Assert.That(await pause.CountAsync().ConfigureAwait(false), Is.Zero, "a Træner doesn't read the pause");
        }
        finally
        {
            // A failed run still removes what it created, over the API: the reservation first, then the class session
            if (classSession is not null)
            {
                await seed.CancelReservationQuietlyAsync(classSession.Id).ConfigureAwait(false);
                await seed.CancelClassSessionQuietlyAsync(classSession.Id).ConfigureAwait(false);
            }
        }
    }

    // Chooses the member in the notification log and asks again until the cell shows, for at most EventWait
    private static async Task ShowLogUntilAsync(IPage staff, string memberEmail, ILocator cell)
    {
        await staff.GotoAsync($"{Origin}/personale/beskeder").ConfigureAwait(false);
        var waited = Stopwatch.StartNew();
        do
        {
            await staff.GetByLabel("Medlem").SelectOptionAsync(new SelectOptionValue { Label = memberEmail }).ConfigureAwait(false);
            await staff.GetByRole(AriaRole.Button, new() { Name = "Vis notifikationer", Exact = true }).ClickAsync().ConfigureAwait(false);
            await staff.WaitForLoadStateAsync(LoadState.NetworkIdle).ConfigureAwait(false);
        }
        while (await cell.CountAsync().ConfigureAwait(false) == 0 && waited.Elapsed <= EventWait);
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
