using MemberPortal.Browser.Tests.Support;
using Microsoft.Playwright;

namespace MemberPortal.Browser.Tests.Flows;

/// <summary>
/// The waitlist flow (#938): <see cref="ApiSeed"/> schedules a class session with one seat, registers member B and
/// member A, and B reserves the seat over the API, so the class session is full before a browser starts. Member A then
/// does only the step under test: "Skriv på venteliste" on that class session at <c>/hold</c>, the entry under
/// "Venteliste" at <c>/mine-bookinger</c>, and "Forlad ventelisten" back out. The flow runs again on the same stack, and
/// a failed run cancels the class session it scheduled through the API.
/// Runs with <c>FITLIFE_BROWSER_TESTS=1</c>; <see cref="BrowserTestFixture"/> skips it in a normal test run.
/// </summary>
[TestFixture]
public sealed class WaitlistTests : TracedPageTest
{
    /// <summary>Shown instead of the free seats on a full class session (ClassSessionRow.FullText).</summary>
    private const string FullText = "Fuldt hold";

    /// <summary>Shown when "Skriv på venteliste" worked (ClassSchedule.WaitlistSentence with A's position).</summary>
    private const string JoinedSentence = "Du står på ventelisten som nummer 1.";

    /// <summary>Shown when "Forlad ventelisten" worked.</summary>
    private const string LeftSentence = "Du står ikke længere på ventelisten.";

    /// <summary>The heading the waitlist entries sit under.</summary>
    private const string WaitlistHeading = "Venteliste";

    /// <summary>Joins A to the waitlist of the class session B filled, sees it under "Venteliste", and leaves it.</summary>
    /// <returns>A task that completes when A has left the waitlist.</returns>
    [Test]
    public async Task Waitlist_AFullClassSession_JoinsFromHoldAndLeavesFromMineBookinger()
    {
        using var seed = new ApiSeed(BrowserTestGate.BaseAddress);
        SeededClassSession? classSession = null;
        try
        {
            // Arrange: the test's own state, over the API, so the browser only does the flow under test
            classSession = await seed.ScheduleClassSessionAsync(capacity: 1).ConfigureAwait(false);
            SeededMember memberB = await seed.RegisterMemberAsync().ConfigureAwait(false);
            await seed.ReserveSeatAsync(memberB, classSession.Id).ConfigureAwait(false);
            SeededMember memberA = await seed.RegisterMemberAsync().ConfigureAwait(false);

            // Act: log in at /log-ind as member A, the account that did not get the seat
            await LogInAsync(memberA.Email, memberA.Password).ConfigureAwait(false);

            // Act: on /hold, the class session the test filled offers A "Skriv på venteliste"
            await Page.GotoAsync(new Uri(BrowserTestGate.BaseAddress, "/hold").ToString()).ConfigureAwait(false);
            ILocator row = RowOf(classSession);
            await Expect(row).ToHaveCountAsync(1).ConfigureAwait(false);
            await Expect(row.GetByText(FullText, new() { Exact = true })).ToBeVisibleAsync().ConfigureAwait(false);
            ILocator join = row.GetByRole(AriaRole.Button, new() { Name = "Skriv på venteliste" });
            await Expect(join).ToBeVisibleAsync().ConfigureAwait(false);

            await join.ClickAsync().ConfigureAwait(false);
            await Expect(Page.GetByText(JoinedSentence)).ToBeVisibleAsync().ConfigureAwait(false);

            // Act: the entry shows under "Venteliste" at /mine-bookinger
            await Page.GotoAsync(new Uri(BrowserTestGate.BaseAddress, "/mine-bookinger").ToString()).ConfigureAwait(false);
            await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = WaitlistHeading })).ToBeVisibleAsync().ConfigureAwait(false);
            ILocator entry = WaitlistEntry(classSession);
            await Expect(entry).ToHaveCountAsync(1).ConfigureAwait(false);
            // The chip's text is the page's, whatever the stylesheet's text-transform shows on screen
            Assert.That(
                await entry.InnerTextAsync().ConfigureAwait(false),
                Does.Contain("Nummer 1 på ventelisten").IgnoreCase.And.Contain(classSession.ClassTypeName),
                "the flow sees its class session on the waitlist");

            // Act: "Forlad ventelisten" removes it
            await entry.GetByRole(AriaRole.Button, new() { Name = "Forlad ventelisten" }).ClickAsync().ConfigureAwait(false);
            await Expect(Page.GetByText(LeftSentence)).ToBeVisibleAsync().ConfigureAwait(false);

            // Assert: it is gone, so the stack can run the flow again
            await Expect(entry).ToHaveCountAsync(0).ConfigureAwait(false);
        }
        finally
        {
            // A failed run still removes what it created, over the API: cancelling the class session removes B's
            // reservation and A's waitlist entry too. The two accounts stay, because no endpoint deletes them, as in
            // tests/postman/e2e/waitlist-flow.
            if (classSession is not null)
            {
                await seed.CancelClassSessionQuietlyAsync(classSession.Id).ConfigureAwait(false);
            }
        }
    }

    // Fills in /log-ind and waits for the logged-in menu
    private async Task LogInAsync(string email, string password)
    {
        await Page.GotoAsync(new Uri(BrowserTestGate.BaseAddress, "/log-ind").ToString()).ConfigureAwait(false);
        await Page.GetByLabel("E-mail").FillAsync(email).ConfigureAwait(false);
        await Page.GetByLabel("Adgangskode").FillAsync(password).ConfigureAwait(false);
        await Page.GetByRole(AriaRole.Button, new() { Name = "Log ind", Exact = true }).ClickAsync().ConfigureAwait(false);
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Log ud", Exact = true })).ToBeVisibleAsync().ConfigureAwait(false);
    }

    // The row of the class session the test scheduled: the instructor name is unique per run (#937)
    private ILocator RowOf(SeededClassSession classSession)
    {
        return Page.GetByRole(AriaRole.Row).Filter(new() { HasText = classSession.InstructorName });
    }

    // The waitlist entry for the class session the test scheduled: A is a fresh member, so it is A's only entry, and the
    // chip under "Venteliste" names the position
    private ILocator WaitlistEntry(SeededClassSession classSession)
    {
        return Page.GetByRole(AriaRole.Listitem).Filter(new() { HasText = classSession.ClassTypeName });
    }
}
