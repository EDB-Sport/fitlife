using Bunit;
using MemberPortal.Web.Clients.Identity;
using MemberPortal.Web.Components.Pages.Account;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// The page <c>/glemt-adgangskode</c> (#1098): a person types the e-mail they log in with, and Identity mails a Nulstillingslink
/// if a Konto has it. The page says the same either way, so it shows nobody who is a member.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class ForgotPasswordTests : BunitContext
{
    private const string Email = "medlem@fitlife.test";

    private readonly FakePasswordResetClient _identity = new();

    public ForgotPasswordTests()
    {
        Services.AddSingleton<IPasswordResetClient>(_identity);
    }

    [Test]
    public void ForgotPassword_HasTheHeadingTheTextTheFieldAndTheButton()
    {
        // Act
        IRenderedComponent<ForgotPassword> cut = Render<ForgotPassword>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("h1").TextContent, Is.EqualTo("Glemt adgangskode"));
            Assert.That(cut.Find("p.intro").TextContent, Is.EqualTo("Skriv den e-mail, du logger ind med. Så sender vi dig et link, hvor du kan vælge en ny adgangskode."));
            Assert.That(cut.Find("label[for=email]").TextContent, Is.EqualTo("E-mail"));
            Assert.That(cut.Find("#email").GetAttribute("type"), Is.EqualTo("email"));
            Assert.That(cut.Find("#email").GetAttribute("autocomplete"), Is.EqualTo("username"));
            Assert.That(cut.Find("button[type=submit]").TextContent, Is.EqualTo("Send link"));
            Assert.That(cut.Find("a[href='/log-ind']").TextContent, Is.EqualTo("Tilbage til Log ind"));
        });
    }

    [Test]
    public void ForgotPassword_SendsTheEmailToIdentity()
    {
        // Arrange
        IRenderedComponent<ForgotPassword> cut = Render<ForgotPassword>();

        // Act
        Submit(cut, Email);

        // Assert
        Assert.That(_identity.LinkRequests, Is.EqualTo(new[] { new PasswordResetLinkRequest(Email) }));
    }

    [Test]
    public void ForgotPassword_WhenSent_SaysAMailIsOnItsWayAndHidesTheForm()
    {
        // Arrange
        IRenderedComponent<ForgotPassword> cut = Render<ForgotPassword>();

        // Act
        Submit(cut, Email);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("[role=status]").TextContent.Trim(), Is.EqualTo("Hvis der findes en konto med den e-mail, har vi sendt et link til den. Linket virker i 60 minutter."));
            Assert.That(cut.FindAll("form"), Is.Empty);
            Assert.That(cut.FindAll("[role=alert]"), Is.Empty);
        });
    }

    [Test]
    public void ForgotPassword_WhenIdentityIsUnavailable_SaysTryAgainLaterAndKeepsTheForm()
    {
        // Arrange
        _identity.Failure = new IdentityUnavailableException("Identity can't be reached.");
        IRenderedComponent<ForgotPassword> cut = Render<ForgotPassword>();

        // Act
        Submit(cut, Email);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("[role=alert]").TextContent.Trim(), Is.EqualTo("Vi kan ikke sende linket lige nu. Prøv igen om lidt."));
            Assert.That(cut.FindAll("form"), Has.Count.EqualTo(1));
            Assert.That(cut.FindAll("[role=status]"), Is.Empty);
        });
    }

    [Test]
    public void ForgotPassword_WithoutAnEmail_DoesNotAskIdentity()
    {
        // Arrange
        IRenderedComponent<ForgotPassword> cut = Render<ForgotPassword>();

        // Act
        Submit(cut, string.Empty);

        // Assert
        Assert.That(_identity.LinkRequests, Is.Empty);
        Assert.That(cut.Find(".validation-message").TextContent, Is.EqualTo("Skriv din e-mail."));
    }

    private static void Submit(IRenderedComponent<ForgotPassword> cut, string email)
    {
        cut.Find("#email").Change(email);
        cut.Find("form").Submit();
    }
}
