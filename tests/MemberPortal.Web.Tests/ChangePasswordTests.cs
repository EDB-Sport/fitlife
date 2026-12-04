using Bunit;
using MemberPortal.Web.Clients.Identity;
using MemberPortal.Web.Components.Pages.Account;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// The page <c>/skift-adgangskode</c> (#1195): a logged-in person gives the current password and a new one, twice. That it needs a
/// log-in is in the integration tests, because only the real pipeline reads <c>[Authorize]</c>.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class ChangePasswordTests : BunitContext
{
    private const string Current = "made-up-password-1";
    private const string New = "made-up-password-2";

    private readonly FakeAccountPasswordClient _identity = new();

    public ChangePasswordTests()
    {
        Services.AddSingleton<IAccountPasswordClient>(_identity);
    }

    [Test]
    public void ChangePassword_HasTheHeadingTheThreeFieldsAndTheButton()
    {
        // Act
        IRenderedComponent<ChangePassword> cut = Render<ChangePassword>();

        // Assert: each label is tied to its input, and the browser's password manager knows which is which
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("h1").TextContent, Is.EqualTo("Skift adgangskode"));
            Assert.That(cut.Find("label[for=current-password]").TextContent, Is.EqualTo("Nuværende adgangskode"));
            Assert.That(cut.Find("label[for=new-password]").TextContent, Is.EqualTo("Ny adgangskode"));
            Assert.That(cut.Find("label[for=repeat-password]").TextContent, Is.EqualTo("Gentag ny adgangskode"));
            Assert.That(string.Join(" | ", cut.FindAll("input[type=password]").Select(input => input.Id)), Is.EqualTo("current-password | new-password | repeat-password"));
            Assert.That(string.Join(" | ", cut.FindAll("input[type=password]").Select(input => input.GetAttribute("autocomplete"))), Is.EqualTo("current-password | new-password | new-password"));
            Assert.That(cut.Find("button[type=submit]").TextContent, Is.EqualTo("Skift adgangskode"));
        });
    }

    [Test]
    public void ChangePassword_SendsTheCurrentAndTheNewPasswordToIdentity()
    {
        // Arrange
        IRenderedComponent<ChangePassword> cut = Render<ChangePassword>();

        // Act
        Submit(cut, Current, New, New);

        // Assert
        Assert.That(_identity.Requests, Is.EqualTo(new[] { new ChangePasswordRequest(Current, New) }));
    }

    [Test]
    public void ChangePassword_WhenChanged_SaysSoAsAStatus()
    {
        // Arrange
        IRenderedComponent<ChangePassword> cut = Render<ChangePassword>();

        // Act
        Submit(cut, Current, New, New);

        // Assert
        Assert.That(cut.Find("[role=status]").TextContent.Trim(), Is.EqualTo("Din adgangskode er skiftet. Brug den nye, næste gang du logger ind."));
        Assert.That(cut.FindAll("[role=alert]"), Is.Empty);
    }

    [Test]
    public void ChangePassword_WhenTheCurrentPasswordIsWrong_SaysSo()
    {
        // Arrange
        _identity.Answer = ChangePasswordAnswer.WrongPassword;
        IRenderedComponent<ChangePassword> cut = Render<ChangePassword>();

        // Act
        Submit(cut, "not-the-password", New, New);

        // Assert
        Assert.That(cut.Find("[role=alert]").TextContent.Trim(), Is.EqualTo("Den nuværende adgangskode er forkert. Din adgangskode er ikke skiftet."));
        Assert.That(cut.FindAll("[role=status]"), Is.Empty);
    }

    [Test]
    public void ChangePassword_WhenIdentityRejectsTheNewPassword_SaysTheRule()
    {
        // Arrange
        _identity.Answer = ChangePasswordAnswer.Rejected;
        IRenderedComponent<ChangePassword> cut = Render<ChangePassword>();

        // Act
        Submit(cut, Current, "kort", "kort");

        // Assert
        Assert.That(cut.Find("[role=alert]").TextContent.Trim(), Is.EqualTo("Den nye adgangskode skal være på mindst 8 tegn. Din adgangskode er ikke skiftet."));
    }

    [Test]
    public void ChangePassword_WhenIdentityIsUnavailable_ShowsTheGenericSentence()
    {
        // Arrange
        _identity.Failure = new IdentityUnavailableException("Identity can't be reached.");
        IRenderedComponent<ChangePassword> cut = Render<ChangePassword>();

        // Act
        Submit(cut, Current, New, New);

        // Assert
        Assert.That(cut.Find("[role=alert]").TextContent.Trim(), Is.EqualTo(ErrorSentences.Generic));
    }

    [Test]
    public void ChangePassword_WhenTheTwoNewPasswordsDiffer_DoesNotAskIdentity()
    {
        // Arrange
        IRenderedComponent<ChangePassword> cut = Render<ChangePassword>();

        // Act
        Submit(cut, Current, New, New + "x");

        // Assert
        Assert.That(_identity.Requests, Is.Empty);
        Assert.That(cut.Find(".validation-message").TextContent, Is.EqualTo("De to nye adgangskoder er ikke ens."));
    }

    [TestCase("", New, New, "Skriv din nuværende adgangskode.")]
    [TestCase(Current, "", "", "Skriv en ny adgangskode.")]
    public void ChangePassword_WithAnEmptyField_DoesNotAskIdentity(string current, string newPassword, string repeat, string sentence)
    {
        // Arrange
        IRenderedComponent<ChangePassword> cut = Render<ChangePassword>();

        // Act
        Submit(cut, current, newPassword, repeat);

        // Assert
        Assert.That(_identity.Requests, Is.Empty);
        Assert.That(cut.FindAll(".validation-message").Select(message => message.TextContent), Does.Contain(sentence));
    }

    [Test]
    public void ChangePassword_AfterAnAnswer_WritesNoPasswordBackIntoThePage()
    {
        // Arrange (#541: a password is never written back into the page)
        _identity.Answer = ChangePasswordAnswer.WrongPassword;
        IRenderedComponent<ChangePassword> cut = Render<ChangePassword>();

        // Act
        Submit(cut, Current, New, New);

        // Assert
        Assert.That(cut.FindAll("input[type=password]").Select(input => input.GetAttribute("value") ?? string.Empty), Is.All.Empty);
        Assert.That(cut.Markup, Does.Not.Contain(Current).And.Not.Contain(New));
    }

    private static void Submit(IRenderedComponent<ChangePassword> cut, string current, string newPassword, string repeat)
    {
        cut.Find("#current-password").Change(current);
        cut.Find("#new-password").Change(newPassword);
        cut.Find("#repeat-password").Change(repeat);
        cut.Find("form").Submit();
    }
}
