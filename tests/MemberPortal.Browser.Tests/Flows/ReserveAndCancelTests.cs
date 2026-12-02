using MemberPortal.Browser.Tests.Support;
using Microsoft.Playwright;

namespace MemberPortal.Browser.Tests.Flows;

/// <summary>
/// The portal's one browser flow (#695, #937), with state the test sets up itself: <see cref="ApiSeed"/> schedules a
/// class session and registers a fresh member, then the browser logs in at <c>/log-ind</c>, reserves a seat on that
/// class session at <c>/hold</c>, sees it at <c>/mine-bookinger</c> and cancels it there. The browser only does the step
/// under test, the flow runs again on the same stack, and a failed run removes what it created through the API.
/// Runs with <c>FITLIFE_BROWSER_TESTS=1</c>; <see cref="BrowserTestFixture"/> skips it in a normal test run.
/// </summary>
[TestFixture]
public sealed class ReserveAndCancelTests : TracedPageTest
{
    /// <summary>Shown when Booking gave the member the seat.</summary>
    private const string ReservedSentence = "Du har en plads på holdet.";

    /// <summary>Shown when "Afmeld" worked.</summary>
    private const string CancelledSentence = "Din booking er afmeldt.";

    /// <summary>The one flow: log in, reserve the seat on the class session the test scheduled, see it, and cancel it.</summary>
    /// <returns>A task that completes when the reservation is cancelled.</returns>
    [Test]
    public async Task ReserveAndCancel_AClassSessionTheTestScheduled_BooksASeatAndCancelsIt()
    {
        using var seed = new ApiSeed(BrowserTestGate.BaseAddress);
        SeededClassSession? classSession = null;
        try
        {
            // Arrange: the test's own state, over the API, so the browser only does the flow under test
            classSession = await seed.ScheduleClassSessionAsync().ConfigureAwait(false);
            SeededMember member = await seed.RegisterMemberAsync().ConfigureAwait(false);

            // Act: log in at /log-ind as the member the test registered
            await LogInAsync(member.Email, member.Password).ConfigureAwait(false);

            // Act: reserve the seat on the class session the test scheduled
            await NavLink("Holdplan").ClickAsync().ConfigureAwait(false);
            ILocator row = RowOf(classSession);
            await Expect(row).ToHaveCountAsync(1).ConfigureAwait(false);
            // The name starts with the visible word and continues with the row (#1123), so it is not an exact match
            ILocator book = row.GetByRole(AriaRole.Button, new() { Name = "Book" });
            await Expect(book).ToBeVisibleAsync().ConfigureAwait(false);

            // What was booked, as both pages show it: the row of the class session the test scheduled
            string date = await row.Locator("xpath=ancestor::section").Locator("h2").InnerTextAsync().ConfigureAwait(false);
            string time = await row.Locator("td").Nth(0).InnerTextAsync().ConfigureAwait(false);
            string classType = await row.Locator("td").Nth(1).InnerTextAsync().ConfigureAwait(false);
            string center = await row.Locator("td").Nth(2).InnerTextAsync().ConfigureAwait(false);
            string when = $"{date} {time}";
            Assert.That(classType, Is.EqualTo(classSession.ClassTypeName), "the row is the class session the test scheduled");
            Assert.That(center, Is.EqualTo(classSession.CenterName), "the row is the class session the test scheduled");

            await book.ClickAsync().ConfigureAwait(false);

            // The answer to the form post: the page is live again only after the book interaction
            await Expect(Page.GetByText(ReservedSentence)).ToBeVisibleAsync().ConfigureAwait(false);

            // Act: the reservation shows at /mine-bookinger
            await NavLink("Mine bookinger").ClickAsync().ConfigureAwait(false);
            ILocator reservation = Reservation(classType, center, when);
            await Expect(reservation).ToHaveCountAsync(1).ConfigureAwait(false);
            Assert.That(await reservation.InnerTextAsync().ConfigureAwait(false), Does.Contain(when.Split(' ')[1]).And.Contain(classType).And.Contain(center), "the flow sees the class session it booked");

            // Act: cancel it
            await reservation.GetByRole(AriaRole.Button, new() { Name = "Afmeld" }).ClickAsync().ConfigureAwait(false);
            await Expect(Page.GetByText(CancelledSentence)).ToBeVisibleAsync().ConfigureAwait(false);

            // Assert: it is gone, so the stack can run the flow again
            await Expect(reservation).ToHaveCountAsync(0).ConfigureAwait(false);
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

    // The log-in: the members-only menu exists only once it worked
    private async Task LogInAsync(string email, string password)
    {
        await Page.GotoAsync(new Uri(BrowserTestGate.BaseAddress, "/log-ind").ToString()).ConfigureAwait(false);
        await Page.GetByLabel("E-mail").FillAsync(email).ConfigureAwait(false);
        await Page.GetByLabel("Adgangskode").FillAsync(password).ConfigureAwait(false);
        await Page.GetByRole(AriaRole.Button, new() { Name = "Log ind", Exact = true }).ClickAsync().ConfigureAwait(false);
        await Expect(NavLink("Mine bookinger")).ToBeVisibleAsync().ConfigureAwait(false);
    }

    // The row of the class session the test scheduled: the instructor name is unique per run (#937)
    private ILocator RowOf(SeededClassSession classSession)
    {
        return Page.Locator("tbody tr").Filter(new() { HasText = classSession.InstructorName });
    }

    // The nav's link, not the dashboard's link with the same text (#735)
    private ILocator NavLink(string name)
    {
        return Page.Locator("#nav-menu").GetByRole(AriaRole.Link, new() { Name = name, Exact = true });
    }

    // The day is its group's heading and the row has the time (#972); when is "dd-MM-yyyy HH:mm", as /hold shows it
    private ILocator Reservation(string classType, string center, string when)
    {
        string[] dayAndTime = when.Split(' ');
        return Page.Locator("section.reservation-day")
            .Filter(new() { Has = Page.Locator("h3").Filter(new() { HasText = dayAndTime[0] }) })
            .Locator("ul.reservations li")
            .Filter(new() { HasText = classType })
            .Filter(new() { HasText = center })
            .Filter(new() { HasText = dayAndTime[1] });
    }
}
