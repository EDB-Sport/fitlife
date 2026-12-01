using MemberPortal.Web.Components.Pages.Membership;

namespace MemberPortal.Web.Tests;

/// <summary>The sentences of <c>/mit-medlemskab</c> live in <see cref="MembershipTexts"/>, word for word as the page showed them (#732).</summary>
public sealed class MembershipTextsTests
{
    [Test]
    public void MembershipTexts_HoldsTheStatusAndPaymentSentences()
    {
        Assert.Multiple(() =>
        {
            Assert.That(MembershipTexts.NotAMember, Is.EqualTo("Du er ikke medlem endnu."));
            Assert.That(MembershipTexts.PaymentReceived, Is.EqualTo("Din betaling er modtaget."));
        });
    }

    [Test]
    public void MembershipTexts_HoldsThePauseSentences()
    {
        Assert.Multiple(() =>
        {
            Assert.That(MembershipTexts.Paused, Is.EqualTo("Dit medlemskab er sat på pause."));
            Assert.That(MembershipTexts.PauseEnded, Is.EqualTo("Din pause er afsluttet."));
            Assert.That(MembershipTexts.PauseFromRequired, Is.EqualTo("Vælg den første dag i pausen."));
            Assert.That(MembershipTexts.PauseToRequired, Is.EqualTo("Vælg den sidste dag i pausen."));
        });
    }

    [Test]
    public void MembershipTexts_HoldsTheCancellationSentences()
    {
        Assert.Multiple(() =>
        {
            Assert.That(MembershipTexts.CancellationQuestion, Is.EqualTo("Vil du opsige dit medlemskab? Der er en måneds opsigelse fra den første i næste måned."));
            Assert.That(MembershipTexts.Cancelled("31-01-2027"), Is.EqualTo("Dit medlemskab er opsagt. Sidste træningsdag er 31-01-2027."));
        });
    }
}
