using MemberPortal.Browser.Tests.Support;
using Microsoft.Playwright;

namespace MemberPortal.Browser.Tests.Flows;

/// <summary>
/// Pay a missing first fee at <c>/mit-medlemskab</c> in a real browser (#966): "Betal nu" is the page's one POST form
/// whose handler is the page's own (#535, #546), so the browser proves the form posts, the fee is charged, and the page
/// shows the fee as paid. A fresh member whose first charge <see cref="ApiSeed.RegisterMemberWithUnpaidFeeAsync"/> had
/// the payment mock decline, so every run starts from Betaling mangler and leaves nothing a rerun meets.
/// Runs with <c>FITLIFE_BROWSER_TESTS=1</c>; <see cref="BrowserTestFixture"/> skips it in a normal test run.
/// </summary>
[TestFixture]
public sealed class PayMissingFeeTests : TracedPageTest
{
    // MembershipStatusText for PaymentMissing and Active
    private const string PaymentMissingStatus = "Betaling mangler";
    private const string AktivStatus = "Aktiv";

    // MembershipTexts.PaymentReceived, shown when "Betal nu" worked
    private const string PaymentReceivedSentence = "Din betaling er modtaget.";

    private static string Origin => BrowserTestGate.BaseAddress.GetLeftPart(UriPartial.Authority);

    /// <summary>Betal nu on a membership that owes a fee shows the fee as paid, on the gateway's port.</summary>
    /// <returns>A task that completes when the paid membership shows.</returns>
    [Test]
    public async Task BetalNu_ForAMemberWithAnUnpaidFee_ShowsTheFeeAsPaid()
    {
        // Arrange: a fresh member whose first fee the payment mock declined
        using var seed = new ApiSeed(BrowserTestGate.BaseAddress);
        SeededMember member = await seed.RegisterMemberWithUnpaidFeeAsync().ConfigureAwait(false);
        await LogInAsync(member).ConfigureAwait(false);

        // Assert: the log-in landed on the front page, on the gateway's port (#893)
        await Expect(Page).ToHaveURLAsync($"{Origin}/").ConfigureAwait(false);
        Assert.That(Page.Url, Is.EqualTo($"{Origin}/"), "the log-in lands on the front page, on the gateway's port");

        // Arrange: the unpaid membership at /mit-medlemskab
        await Page.GotoAsync($"{Origin}/mit-medlemskab").ConfigureAwait(false);
        await Expect(Page.GetByText(PaymentMissingStatus, new() { Exact = true })).ToBeVisibleAsync().ConfigureAwait(false);
        ILocator pay = Page.GetByRole(AriaRole.Button, new() { Name = "Betal nu", Exact = true });
        await Expect(pay).ToBeVisibleAsync().ConfigureAwait(false);

        // Act: Betal nu
        await pay.ClickAsync().ConfigureAwait(false);

        // Assert: the page shows the fee as paid, on the page's own address and the gateway's port
        await Expect(Page.GetByText(PaymentReceivedSentence)).ToBeVisibleAsync().ConfigureAwait(false);
        await Expect(Page.GetByText(AktivStatus, new() { Exact = true })).ToBeVisibleAsync().ConfigureAwait(false);
        await Expect(Page.GetByText(PaymentMissingStatus, new() { Exact = true })).ToHaveCountAsync(0).ConfigureAwait(false);
        await Expect(pay).ToHaveCountAsync(0).ConfigureAwait(false);
        Assert.That(Page.Url, Is.EqualTo($"{Origin}/mit-medlemskab"), "the form post stays on the page, on the gateway's port");

        // Assert: the paid state is Membership's, so the page still shows it when read again
        await Page.GotoAsync($"{Origin}/mit-medlemskab").ConfigureAwait(false);
        await Expect(Page.GetByText(AktivStatus, new() { Exact = true })).ToBeVisibleAsync().ConfigureAwait(false);
        Assert.That(await pay.CountAsync().ConfigureAwait(false), Is.Zero, "nothing is left to pay");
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
