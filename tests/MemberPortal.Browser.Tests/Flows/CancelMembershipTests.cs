using MemberPortal.Browser.Tests.Support;
using Microsoft.Playwright;

namespace MemberPortal.Browser.Tests.Flows;

/// <summary>
/// Cancel a membership through its two-step confirmation in a real browser (#959), then check that the portal and Booking
/// agree (#895: the portal said "Aktiv" while Booking refused). An Opsagt membership may still book until its last
/// training day (#913), so the portal shows Opsagt with that day, and booking a class session before it is accepted.
/// Destructive, so a fresh member and a class session of its own from <see cref="ApiSeed"/>, never a demo account.
/// Runs with <c>FITLIFE_BROWSER_TESTS=1</c>; <see cref="BrowserTestFixture"/> skips it in a normal test run.
/// </summary>
[TestFixture]
public sealed class CancelMembershipTests : TracedPageTest
{
    // MembershipTexts.Cancelled starts with this; the last training day follows
    private const string CancelledSentenceStart = "Dit medlemskab er opsagt. Sidste træningsdag er";

    // MembershipStatusText for Cancelled
    private const string OpsagtStatus = "Opsagt";

    // Shown when Booking gave the member the seat (ReserveAndCancelTests)
    private const string ReservedSentence = "Du har en plads på holdet.";

    private static string Origin => BrowserTestGate.BaseAddress.GetLeftPart(UriPartial.Authority);

    /// <summary>Opsig, then Bekræft: the portal shows Opsagt with the last training day, and Booking still takes a seat before it.</summary>
    /// <returns>A task that completes when the seat is booked.</returns>
    [Test]
    public async Task CancelMembership_WithTheConfirmation_ShowsOpsagtAndBookingAgrees()
    {
        using var seed = new ApiSeed(BrowserTestGate.BaseAddress);
        SeededClassSession? classSession = null;
        try
        {
            // Arrange: a class session a week ahead, before any last training day, and a fresh member
            classSession = await seed.ScheduleClassSessionAsync().ConfigureAwait(false);
            SeededMember member = await seed.RegisterMemberAsync().ConfigureAwait(false);
            await LogInAsync(member).ConfigureAwait(false);
            await Page.GotoAsync($"{Origin}/mit-medlemskab").ConfigureAwait(false);

            // Act: the two steps
            await Page.GetByRole(AriaRole.Button, new() { Name = "Opsig medlemskab", Exact = true }).ClickAsync().ConfigureAwait(false);
            await Page.GetByRole(AriaRole.Button, new() { Name = "Bekræft opsigelse", Exact = true }).ClickAsync().ConfigureAwait(false);

            // Assert: the notice period, as the portal shows it
            await Expect(Page.GetByText(CancelledSentenceStart)).ToBeVisibleAsync().ConfigureAwait(false);
            await Expect(Page.GetByText(OpsagtStatus, new() { Exact = true })).ToBeVisibleAsync().ConfigureAwait(false);
            await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Opsig medlemskab", Exact = true })).ToHaveCountAsync(0).ConfigureAwait(false);

            // Act: book the class session the test scheduled, before the last training day
            await Page.GotoAsync($"{Origin}/hold").ConfigureAwait(false);
            ILocator row = Page.GetByRole(AriaRole.Row).Filter(new() { HasText = classSession.InstructorName });
            await row.GetByRole(AriaRole.Button, new() { Name = "Book", Exact = true }).ClickAsync().ConfigureAwait(false);

            // Assert: Booking agrees with the portal: an Opsagt member keeps the right to book until the last training day
            await Expect(Page.GetByText(ReservedSentence)).ToBeVisibleAsync().ConfigureAwait(false);
            Assert.That(await Page.GetByText(ReservedSentence).CountAsync().ConfigureAwait(false), Is.EqualTo(1), "Booking took the seat of an Opsagt member");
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
    private async Task LogInAsync(SeededMember member)
    {
        await Page.GotoAsync($"{Origin}/log-ind").ConfigureAwait(false);
        await Page.GetByLabel("E-mail").FillAsync(member.Email).ConfigureAwait(false);
        await Page.GetByLabel("Adgangskode").FillAsync(member.Password).ConfigureAwait(false);
        await Page.GetByRole(AriaRole.Button, new() { Name = "Log ind", Exact = true }).ClickAsync().ConfigureAwait(false);
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Log ud", Exact = true })).ToBeVisibleAsync().ConfigureAwait(false);
    }
}
