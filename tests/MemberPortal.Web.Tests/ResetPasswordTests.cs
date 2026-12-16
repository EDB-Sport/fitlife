using Bunit;
using MemberPortal.Web.Clients.Identity;
using MemberPortal.Web.Components.Pages.Account;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// The page <c>/nulstil-adgangskode?token=...</c> (#1098), which the Nulstillingslink in the e-mail opens: the person types a new
/// password twice, Identity sets it with the link's token, and the page sends them to Log ind with a confirmation.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class ResetPasswordTests : BunitContext
{
    private const string Token = "made-up-token_1-2";
    private const string New = "made-up-password-2";
    private const string AskAgain = "Bed om et nyt link";

    private readonly FakePasswordResetClient _identity = new();

    public ResetPasswordTests()
    {
        Services.AddSingleton<IPasswordResetClient>(_identity);
    }

    [Test]
    public void ResetPassword_HasTheHeadingTheTwoFieldsAndTheButton()
    {
        // Arrange
        OpenTheLink(Token);

        // Act
        IRenderedComponent<ResetPassword> cut = Render<ResetPassword>();

        // Assert: each label is tied to its input, and the browser's password manager offers a new password
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("h1").TextContent, Is.EqualTo("Vælg en ny adgangskode"));
            Assert.That(cut.Find("label[for=new-password]").TextContent, Is.EqualTo("Ny adgangskode"));
            Assert.That(cut.Find("label[for=repeat-password]").TextContent, Is.EqualTo("Gentag ny adgangskode"));
            Assert.That(string.Join(" | ", cut.FindAll("input[type=password]").Select(input => input.GetAttribute("autocomplete"))), Is.EqualTo("new-password | new-password"));
            Assert.That(cut.Find("button[type=submit]").TextContent, Is.EqualTo("Gem ny adgangskode"));
        });
    }

    [Test]
    public void ResetPassword_SendsTheLinksTokenAndTheNewPasswordToIdentity()
    {
        // Arrange
        OpenTheLink(Token);
        IRenderedComponent<ResetPassword> cut = Render<ResetPassword>();

        // Act
        Submit(cut, New, New);

        // Assert
        Assert.That(_identity.ResetRequests, Is.EqualTo(new[] { new ResetPasswordRequest(Token, New) }));
    }

    [Test]
    public void ResetPassword_WhenSet_GoesToLogIndWithTheConfirmation()
    {
        // Arrange
        OpenTheLink(Token);
        IRenderedComponent<ResetPassword> cut = Render<ResetPassword>();

        // Act
        Submit(cut, New, New);

        // Assert
        Assert.That(new Uri(Services.GetRequiredService<NavigationManager>().Uri).PathAndQuery, Is.EqualTo("/log-ind?nulstillet=true"));
    }

    [TestCase(ResetPasswordAnswer.LinkExpired, "Linket er udløbet. Et link virker kun i 60 minutter.")]
    [TestCase(ResetPasswordAnswer.LinkAlreadyUsed, "Linket er allerede brugt. Et link virker kun én gang.")]
    [TestCase(ResetPasswordAnswer.UnknownLink, "Linket virker ikke. Tjek, at du har kopieret hele linket fra e-mailen.")]
    public void ResetPassword_WhenTheLinkCantBeUsed_SaysWhyAndLinksToANewOne(ResetPasswordAnswer answer, string sentence)
    {
        // Arrange
        _identity.Answer = answer;
        OpenTheLink(Token);
        IRenderedComponent<ResetPassword> cut = Render<ResetPassword>();

        // Act
        Submit(cut, New, New);

        // Assert: the form is gone, as the link can't set a password any more
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("[role=alert]").TextContent.Trim(), Is.EqualTo(sentence));
            Assert.That(cut.Find("a[href='/glemt-adgangskode']").TextContent, Is.EqualTo(AskAgain));
            Assert.That(cut.FindAll("form"), Is.Empty);
        });
    }

    [Test]
    public void ResetPassword_WhenTheNewPasswordIsTooShort_SaysTheRuleAndKeepsTheForm()
    {
        // Arrange
        _identity.Answer = ResetPasswordAnswer.PasswordTooShort;
        OpenTheLink(Token);
        IRenderedComponent<ResetPassword> cut = Render<ResetPassword>();

        // Act
        Submit(cut, "kort", "kort");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("[role=alert]").TextContent.Trim(), Is.EqualTo("Den nye adgangskode skal være på mindst 8 tegn. Din adgangskode er ikke skiftet."));
            Assert.That(cut.FindAll("form"), Has.Count.EqualTo(1));
        });
    }

    [Test]
    public void ResetPassword_WhenIdentityIsUnavailable_SaysTryAgainLaterAndKeepsTheForm()
    {
        // Arrange
        _identity.Failure = new IdentityUnavailableException("Identity can't be reached.");
        OpenTheLink(Token);
        IRenderedComponent<ResetPassword> cut = Render<ResetPassword>();

        // Act
        Submit(cut, New, New);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("[role=alert]").TextContent.Trim(), Is.EqualTo("Vi kan ikke gemme din nye adgangskode lige nu. Prøv igen om lidt."));
            Assert.That(cut.FindAll("form"), Has.Count.EqualTo(1));
        });
    }

    [Test]
    public void ResetPassword_WithoutAToken_SaysTheLinkDoesntWorkAndShowsNoForm()
    {
        // Arrange
        Services.GetRequiredService<NavigationManager>().NavigateTo("/nulstil-adgangskode");

        // Act
        IRenderedComponent<ResetPassword> cut = Render<ResetPassword>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("[role=alert]").TextContent.Trim(), Is.EqualTo("Linket virker ikke. Tjek, at du har kopieret hele linket fra e-mailen."));
            Assert.That(cut.Find("a[href='/glemt-adgangskode']").TextContent, Is.EqualTo(AskAgain));
            Assert.That(cut.FindAll("form"), Is.Empty);
        });
    }

    [Test]
    public void ResetPassword_WhenTheTwoNewPasswordsDiffer_DoesNotAskIdentity()
    {
        // Arrange
        OpenTheLink(Token);
        IRenderedComponent<ResetPassword> cut = Render<ResetPassword>();

        // Act
        Submit(cut, New, New + "x");

        // Assert
        Assert.That(_identity.ResetRequests, Is.Empty);
        Assert.That(cut.Find(".validation-message").TextContent, Is.EqualTo("De to nye adgangskoder er ikke ens."));
    }

    [Test]
    public void ResetPassword_WithoutANewPassword_DoesNotAskIdentity()
    {
        // Arrange
        OpenTheLink(Token);
        IRenderedComponent<ResetPassword> cut = Render<ResetPassword>();

        // Act
        Submit(cut, string.Empty, string.Empty);

        // Assert
        Assert.That(_identity.ResetRequests, Is.Empty);
        Assert.That(cut.FindAll(".validation-message").Select(message => message.TextContent), Does.Contain("Skriv en ny adgangskode."));
    }

    [Test]
    public void ResetPassword_AfterAnAnswer_WritesNoPasswordBackIntoThePage()
    {
        // Arrange (#541: a password is never written back into the page)
        _identity.Answer = ResetPasswordAnswer.PasswordTooShort;
        OpenTheLink(Token);
        IRenderedComponent<ResetPassword> cut = Render<ResetPassword>();

        // Act
        Submit(cut, New, New);

        // Assert
        Assert.That(cut.FindAll("input[type=password]").Select(input => input.GetAttribute("value") ?? string.Empty), Is.All.Empty);
        Assert.That(cut.Markup, Does.Not.Contain(New));
    }

    private static void Submit(IRenderedComponent<ResetPassword> cut, string newPassword, string repeat)
    {
        cut.Find("#new-password").Change(newPassword);
        cut.Find("#repeat-password").Change(repeat);
        cut.Find("form").Submit();
    }

    private void OpenTheLink(string token)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/nulstil-adgangskode?token={Uri.EscapeDataString(token)}");
    }
}
