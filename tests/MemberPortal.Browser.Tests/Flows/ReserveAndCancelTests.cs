using Microsoft.Playwright;
using Microsoft.Playwright.NUnit;

namespace MemberPortal.Browser.Tests.Flows;

/// <summary>
/// The portal's one browser flow (#695), with the Medlem demo account: log in at <c>/log-ind</c>, reserve a seat
/// at <c>/hold</c>, see it at <c>/mine-bookinger</c> and cancel it there, so the flow runs again on the same stack.
/// Runs with <c>FITLIFE_BROWSER_TESTS=1</c>; <see cref="BrowserTestFixture"/> skips it in a normal test run.
/// </summary>
[TestFixture]
public sealed class ReserveAndCancelTests : TracedPageTest
{
    private const string MedlemEmail = "medlem@fitlife.example";

    // .env.example's made-up value, the one CI uses; a stack with another password sets FITLIFE_MEDLEM_PASSWORD
    private const string DefaultMedlemPassword = "change-me-demo-medlem";

    /// <summary>Shown at <c>/mit-medlemskab</c> when the account has not joined yet.</summary>
    private const string NotAMemberSentence = "Du er ikke medlem endnu.";

    /// <summary>Shown when Booking gave the member the seat.</summary>
    private const string ReservedSentence = "Du har en plads på holdet.";

    /// <summary>Shown when "Afmeld" worked.</summary>
    private const string CancelledSentence = "Din booking er afmeldt.";

    private static string MedlemPassword =>
        BrowserTestGate.Value("FITLIFE_MEDLEM_PASSWORD") ?? DefaultMedlemPassword;

    /// <summary>The one flow: log in, reserve the first free seat, see it, and cancel it.</summary>
    /// <returns>A task that completes when the reservation is cancelled.</returns>
    [Test]
    public async Task ReserveAndCancel_TheMedlemDemoAccount_BooksASeatAndCancelsIt()
    {
        string? classType = null;
        string? center = null;
        string? when = null;
        bool booked = false;

        try
        {
            // Act: log in at /log-ind
            await LogInAsync().ConfigureAwait(false);

            // Arrange: Booking refuses every seat without an active membership, and a fresh stack has none. Join
            // through the portal's own page, once per stack, as a person would.
            await JoinIfNeededAsync().ConfigureAwait(false);

            // Act: reserve the first free seat at /hold
            await NavLink("Holdplan").ClickAsync().ConfigureAwait(false);
            ILocator book = Page.GetByRole(AriaRole.Button, new() { Name = "Book", Exact = true }).First;
            await Expect(book).ToBeVisibleAsync().ConfigureAwait(false);

            // What was booked, as both pages show it, so the flow cancels its own reservation and no other
            ILocator row = book.Locator("xpath=ancestor::tr");
            string date = await row.Locator("xpath=ancestor::section").Locator("h2").InnerTextAsync().ConfigureAwait(false);
            string time = await row.Locator("td").Nth(0).InnerTextAsync().ConfigureAwait(false);
            classType = await row.Locator("td").Nth(1).InnerTextAsync().ConfigureAwait(false);
            center = await row.Locator("td").Nth(2).InnerTextAsync().ConfigureAwait(false);
            when = $"{date} {time}";

            await book.ClickAsync().ConfigureAwait(false);
            booked = true;

            // The answer to the form post: the page is live again only after the book interaction
            await Expect(Page.GetByText(ReservedSentence)).ToBeVisibleAsync().ConfigureAwait(false);

            // Act: the reservation shows at /mine-bookinger
            await NavLink("Mine bookinger").ClickAsync().ConfigureAwait(false);
            ILocator reservation = Reservation(classType, center, when);
            await Expect(reservation).ToHaveCountAsync(1).ConfigureAwait(false);
            Assert.That(await reservation.InnerTextAsync().ConfigureAwait(false), Does.Contain(when.Split(' ')[1]).And.Contain(classType).And.Contain(center), "the flow sees the class session it booked");

            // Act: cancel it
            await reservation.GetByRole(AriaRole.Button, new() { Name = "Afmeld", Exact = true }).ClickAsync().ConfigureAwait(false);
            await Expect(Page.GetByText(CancelledSentence)).ToBeVisibleAsync().ConfigureAwait(false);
            booked = false;

            // Assert: it is gone, so the stack can run the flow again
            await Expect(reservation).ToHaveCountAsync(0).ConfigureAwait(false);
        }
        finally
        {
            // A failed assertion after the booking must not leave the seat behind for the next run
            if (booked && classType is not null && center is not null && when is not null)
            {
                await CancelQuietlyAsync(classType, center, when).ConfigureAwait(false);
            }
        }
    }

    // The log-in: the members-only menu exists only once it worked
    private async Task LogInAsync()
    {
        await Page.GotoAsync(new Uri(BrowserTestGate.BaseAddress, "/log-ind").ToString()).ConfigureAwait(false);
        await Page.GetByLabel("E-mail").FillAsync(MedlemEmail).ConfigureAwait(false);
        await Page.GetByLabel("Adgangskode").FillAsync(MedlemPassword).ConfigureAwait(false);
        await Page.GetByRole(AriaRole.Button, new() { Name = "Log ind", Exact = true }).ClickAsync().ConfigureAwait(false);
        await Expect(NavLink("Mine bookinger")).ToBeVisibleAsync().ConfigureAwait(false);
    }

    private async Task JoinIfNeededAsync()
    {
        await NavLink("Mit medlemskab").ClickAsync().ConfigureAwait(false);

        // blazor.web.js navigates a plain link without a document load, so the click returns before the page it
        // fetched is there. The sentence below is no auto-waiting locator: wait for the page's heading first.
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Mit medlemskab", Level = 1 })).ToBeVisibleAsync().ConfigureAwait(false);

        if (await Page.GetByText(NotAMemberSentence).CountAsync().ConfigureAwait(false) == 0)
        {
            // The membership details are the page's only other state; an error alert must not look like a joined
            // member, because then the flow would fail later at the reservation and say nothing about the cause
            await Expect(Page.Locator("#membership-type")).ToBeVisibleAsync().ConfigureAwait(false);
            return;
        }

        await Page.GetByRole(AriaRole.Link, new() { Name = "Bliv medlem", Exact = true }).ClickAsync().ConfigureAwait(false);
        await Page.GetByLabel("Navn").FillAsync("Demo Medlem").ConfigureAwait(false);
        await Page.GetByRole(AriaRole.Button, new() { Name = "Bliv medlem", Exact = true }).ClickAsync().ConfigureAwait(false);

        // The page redirects to the front page once Membership has joined the account and its first fee is paid
        await Expect(Page).ToHaveURLAsync(new Uri(BrowserTestGate.BaseAddress, "/").ToString()).ConfigureAwait(false);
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

    // The cleanup of a failed run: cancel the reservation the flow made, if it is still there
    private async Task CancelQuietlyAsync(string classType, string center, string when)
    {
        try
        {
            await Page.GotoAsync(new Uri(BrowserTestGate.BaseAddress, "/mine-bookinger").ToString()).ConfigureAwait(false);
            ILocator reservation = Reservation(classType, center, when);
            if (await reservation.CountAsync().ConfigureAwait(false) == 1)
            {
                await reservation.GetByRole(AriaRole.Button, new() { Name = "Afmeld", Exact = true }).ClickAsync().ConfigureAwait(false);
                await Expect(Page.GetByText(CancelledSentence)).ToBeVisibleAsync().ConfigureAwait(false);
            }
        }
        catch (PlaywrightException)
        {
            // The test has already failed; a cleanup that can't reach the page must not hide that failure
        }
    }
}
