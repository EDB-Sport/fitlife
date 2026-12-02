using System.Diagnostics;
using MemberPortal.Browser.Tests.Support;
using Microsoft.Playwright;

namespace MemberPortal.Browser.Tests.Flows;

/// <summary>
/// Booking → RabbitMQ → Notification → portal in a real browser (#961): a fresh member books a class session of its own,
/// and the demo Træner, in a browser context of its own, chooses that member at <c>/personale/beskeder</c> (#894) and sees
/// the booking's confirmation. The event takes a moment, so the Træner asks again until it shows, for at most
/// <see cref="EventWait"/>; there is no fixed sleep. The flow removes its reservation and class session afterwards.
/// Runs with <c>FITLIFE_BROWSER_TESTS=1</c>; <see cref="BrowserTestFixture"/> skips it in a normal test run.
/// </summary>
[TestFixture]
public sealed class NotificationLogTests : TracedPageTest
{
    // The demo Træner from .env.example (#237); a stack with another password sets FITLIFE_TRAENER_PASSWORD
    private const string TraenerEmail = "traener@fitlife.example";
    private const string DefaultTraenerPassword = "change-me-demo-traener";

    // Shown when Booking gave the member the seat (ReserveAndCancelTests)
    private const string ReservedSentence = "Du har en plads på holdet.";

    // The start of Notification's text for ReservationMade (Notification.For)
    private const string ConfirmationStart = "Din booking på holdet den";

    // How long the event may take from Booking to the log: RabbitMQ and the consumer, with CI margin
    private static readonly TimeSpan EventWait = TimeSpan.FromSeconds(30);

    private static string Origin => BrowserTestGate.BaseAddress.GetLeftPart(UriPartial.Authority);

    /// <summary>A member books; the Træner sees the booking's confirmation in that member's notification log.</summary>
    /// <returns>A task that completes when the confirmation shows.</returns>
    [Test]
    public async Task NotificationLog_AfterAMemberBooks_ShowsTheBookingsConfirmation()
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
            await row.GetByRole(AriaRole.Button, new() { Name = "Book", Exact = true }).ClickAsync().ConfigureAwait(false);
            await Expect(Page.GetByText(ReservedSentence)).ToBeVisibleAsync().ConfigureAwait(false);

            // Act: the Træner chooses the member in the notification log, and asks until the event has arrived
            await LogInAsync(staff, TraenerEmail, BrowserTestGate.Value("FITLIFE_TRAENER_PASSWORD") ?? DefaultTraenerPassword).ConfigureAwait(false);
            await staff.GotoAsync($"{Origin}/personale/beskeder").ConfigureAwait(false);
            ILocator confirmation = staff.GetByRole(AriaRole.Cell).Filter(new() { HasText = ConfirmationStart });
            var waited = Stopwatch.StartNew();
            while (true)
            {
                await staff.GetByLabel("Medlem").SelectOptionAsync(new SelectOptionValue { Label = member.Email }).ConfigureAwait(false);
                await staff.GetByRole(AriaRole.Button, new() { Name = "Vis notifikationer", Exact = true }).ClickAsync().ConfigureAwait(false);
                await staff.WaitForLoadStateAsync(LoadState.NetworkIdle).ConfigureAwait(false);
                if (await confirmation.CountAsync().ConfigureAwait(false) > 0 || waited.Elapsed > EventWait)
                {
                    break;
                }
            }

            // Assert
            await Expect(confirmation.First).ToBeVisibleAsync().ConfigureAwait(false);
            Assert.That(await confirmation.CountAsync().ConfigureAwait(false), Is.EqualTo(1), $"one confirmation of the booking within {EventWait.TotalSeconds} s");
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
