using Bunit;
using MemberPortal.Web.Clients.Membership;
using MemberPortal.Web.Components.Pages.Membership;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>The member's choice on <c>/mit-medlemskab</c>: whether others on the same class session see the first name (#1145).</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class FirstNameChoiceTests : BunitContext
{
    private readonly FakeNameVisibilityClient _membership = new();

    public FirstNameChoiceTests()
    {
        Services.AddSingleton<INameVisibilityClient>(_membership);
    }

    [Test]
    public void FirstNameChoice_WhenHidden_OffersToShowIt()
    {
        // Act
        IRenderedComponent<FirstNameChoice> cut = RenderChoice(showsFirstName: false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("h2").TextContent, Is.EqualTo("Dit navn på hold"));
            Assert.That(cut.Find(".first-name-choice p").TextContent, Is.EqualTo("Andre medlemmer kan ikke se dit navn."));
            Assert.That(VisibleForms(cut), Is.EqualTo("Vis mit fornavn"));
        });
    }

    [Test]
    public void FirstNameChoice_WhenShown_OffersToHideIt()
    {
        // Act
        IRenderedComponent<FirstNameChoice> cut = RenderChoice(showsFirstName: true);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find(".first-name-choice p").TextContent, Is.EqualTo("Medlemmer på samme hold som dig kan se dit fornavn."));
            Assert.That(VisibleForms(cut), Is.EqualTo("Skjul mit fornavn"));
        });
    }

    [Test]
    public void FirstNameChoice_Show_SendsTheChoiceAndConfirms()
    {
        // Arrange
        IRenderedComponent<FirstNameChoice> cut = RenderChoice(showsFirstName: false);

        // Act
        cut.Find("form.show-first-name").Submit();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_membership.Choices.Single(), Is.True);
            Assert.That(cut.Find(".alert-success").TextContent.Trim(), Is.EqualTo("Dit fornavn vises nu."));
            Assert.That(VisibleForms(cut), Is.EqualTo("Skjul mit fornavn"));
        });
    }

    [Test]
    public void FirstNameChoice_Hide_SendsTheChoiceAndConfirms()
    {
        // Arrange
        IRenderedComponent<FirstNameChoice> cut = RenderChoice(showsFirstName: true);

        // Act
        cut.Find("form.hide-first-name").Submit();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_membership.Choices.Single(), Is.False);
            Assert.That(cut.Find(".alert-success").TextContent.Trim(), Is.EqualTo("Dit fornavn er skjult."));
            Assert.That(VisibleForms(cut), Is.EqualTo("Vis mit fornavn"));
        });
    }

    [Test]
    public void FirstNameChoice_WhenMembershipIsUnavailable_KeepsTheChoiceAndShowsTheSentence()
    {
        // Arrange
        _membership.Failure = new MembershipUnavailableException("down");
        IRenderedComponent<FirstNameChoice> cut = RenderChoice(showsFirstName: false);

        // Act
        cut.Find("form.show-first-name").Submit();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("[role=alert]").TextContent.Trim(), Is.EqualTo("Det lykkedes ikke. Prøv igen om lidt."));
            Assert.That(VisibleForms(cut), Is.EqualTo("Vis mit fornavn"));
        });
    }

    [Test]
    public void FirstNameChoice_WhenMembershipSaysNo_KeepsTheChoiceAndShowsTheSentence()
    {
        // Arrange
        _membership.ChoiceAnswer = FakeNameVisibilityClient.NotAMember();
        IRenderedComponent<FirstNameChoice> cut = RenderChoice(showsFirstName: false);

        // Act
        cut.Find("form.show-first-name").Submit();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("[role=alert]").TextContent.Trim(), Is.EqualTo("Det lykkedes ikke. Prøv igen om lidt."));
            Assert.That(VisibleForms(cut), Is.EqualTo("Vis mit fornavn"));
        });
    }

    private IRenderedComponent<FirstNameChoice> RenderChoice(bool showsFirstName)
    {
        return Render<FirstNameChoice>(parameters => parameters.Add(component => component.ShowsFirstName, showsFirstName));
    }

    // Both forms are always on the page, so either can be posted; one is hidden
    private static string VisibleForms(IRenderedComponent<FirstNameChoice> cut)
    {
        return string.Join(" | ", cut.FindAll("form:not([hidden])").Select(form => form.TextContent.Trim()));
    }
}
