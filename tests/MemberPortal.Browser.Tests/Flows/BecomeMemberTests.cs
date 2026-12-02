using MemberPortal.Browser.Tests.Support;
using Microsoft.Playwright;

namespace MemberPortal.Browser.Tests.Flows;

/// <summary>
/// "Bliv medlem" from a fresh account in a real browser (#939). Before, only <c>medlem@fitlife.example</c> joined, once per
/// stack, as a side effect. <see cref="ApiSeed.RegisterAccountAsync"/> creates an account with a unique e-mail that hasn't
/// joined, so every run starts from scratch and leaves nothing a rerun meets.
/// Runs with <c>FITLIFE_BROWSER_TESTS=1</c>; <see cref="BrowserTestFixture"/> skips it in a normal test run.
/// </summary>
[TestFixture]
public sealed class BecomeMemberTests : TracedPageTest
{
    // MembershipTexts.NotAMember, on /mit-medlemskab before joining
    private const string NotAMemberSentence = "Du er ikke medlem endnu.";

    // MembershipStatusText for Active: the compose stack's payment mock approves the first fee
    private const string AktivStatus = "Aktiv";

    private static string Origin => BrowserTestGate.BaseAddress.GetLeftPart(UriPartial.Authority);

    /// <summary>A fresh account logs in, goes through Bliv medlem, lands on its overview, and Mit medlemskab shows the membership.</summary>
    /// <returns>A task that completes when the membership shows.</returns>
    [Test]
    public async Task BlivMedlem_FromAFreshAccount_ShowsTheNewMembership()
    {
        // Arrange: an account with a unique e-mail, logged in, not a member yet
        using var seed = new ApiSeed(BrowserTestGate.BaseAddress);
        SeededMember account = await seed.RegisterAccountAsync().ConfigureAwait(false);
        await LogInAsync(account).ConfigureAwait(false);
        await Page.GotoAsync($"{Origin}/mit-medlemskab").ConfigureAwait(false);
        await Expect(Page.GetByText(NotAMemberSentence)).ToBeVisibleAsync().ConfigureAwait(false);

        // Act: Bliv medlem, from the page's own link
        await Page.GetByRole(AriaRole.Main).GetByRole(AriaRole.Link, new() { Name = "Bliv medlem", Exact = true }).ClickAsync().ConfigureAwait(false);
        await Page.GetByLabel("Navn").FillAsync("Browser Test").ConfigureAwait(false);
        await Page.GetByRole(AriaRole.Button, new() { Name = "Bliv medlem", Exact = true }).ClickAsync().ConfigureAwait(false);

        // Assert: joining ends on the member's overview (#1100), on the gateway's port
        await Expect(Page).ToHaveURLAsync($"{Origin}/overblik").ConfigureAwait(false);
        Assert.That(Page.Url, Is.EqualTo($"{Origin}/overblik"), "joining lands on Mit overblik");

        // Assert: Mit medlemskab shows the new, active membership
        await Page.GotoAsync($"{Origin}/mit-medlemskab").ConfigureAwait(false);
        await Expect(Page.GetByText(AktivStatus, new() { Exact = true })).ToBeVisibleAsync().ConfigureAwait(false);
        await Expect(Page.GetByText(NotAMemberSentence)).ToHaveCountAsync(0).ConfigureAwait(false);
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
