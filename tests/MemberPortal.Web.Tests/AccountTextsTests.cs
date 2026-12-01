using MemberPortal.Web.Components.Pages.Account;

namespace MemberPortal.Web.Tests;

/// <summary>The account pages' sentences live in <see cref="AccountTexts"/>, word for word as the pages showed them (#732).</summary>
public sealed class AccountTextsTests
{
    [Test]
    public void AccountTexts_HoldsTheLogInSentences()
    {
        Assert.Multiple(() =>
        {
            Assert.That(AccountTexts.WrongLogIn, Is.EqualTo("Forkert e-mail eller adgangskode."));
            Assert.That(AccountTexts.LogInTryAgainLater, Is.EqualTo("Vi kan ikke logge dig ind lige nu. Prøv igen om lidt."));
            Assert.That(AccountTexts.EmailRequired, Is.EqualTo("Skriv din e-mail."));
            Assert.That(AccountTexts.SecretRequired, Is.EqualTo("Skriv din adgangskode."));
        });
    }

    [Test]
    public void AccountTexts_HoldsTheBecomeMemberSentence()
    {
        Assert.That(AccountTexts.NameRequired, Is.EqualTo("Skriv dit navn."));
    }
}
