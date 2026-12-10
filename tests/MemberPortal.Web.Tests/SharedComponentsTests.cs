using Bunit;
using MemberPortal.Web.Components.Shared;
using Microsoft.AspNetCore.Components.Forms;

namespace MemberPortal.Web.Tests;

/// <summary>
/// The shared components the page issues build on (#728): the ARIA role, the label tied to its input, and the
/// validation message next to it, so a page can rely on them.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class SharedComponentsTests : BunitContext
{
    [Test]
    public void Alert_Success_HasRoleStatus()
    {
        // Act
        IRenderedComponent<Alert> cut = Render<Alert>(parameters => parameters
            .Add(p => p.Kind, AlertKind.Success)
            .AddChildContent("Gemt."));

        // Assert
        Assert.That(cut.Find("div.alert-success").GetAttribute("role"), Is.EqualTo("status"));
        Assert.That(cut.Find("[role=status]").TextContent, Is.EqualTo("Gemt."));
    }

    [Test]
    public void Alert_Error_HasRoleAlert()
    {
        // Act
        IRenderedComponent<Alert> cut = Render<Alert>(parameters => parameters
            .Add(p => p.Kind, AlertKind.Error)
            .AddChildContent("Der skete en fejl."));

        // Assert
        Assert.That(cut.Find("div.alert-danger").GetAttribute("role"), Is.EqualTo("alert"));
        Assert.That(cut.Find("[role=alert]").TextContent, Is.EqualTo("Der skete en fejl."));
    }

    [Test]
    public void FormField_TiesTheLabelToTheInput()
    {
        // Arrange
        var model = new FieldModel();

        // Act
        IRenderedComponent<FormField<string>> cut = Render<FormField<string>>(parameters => parameters
            .AddCascadingValue(new EditContext(model))
            .Add(p => p.Id, "email")
            .Add(p => p.Label, "E-mail")
            .Add(p => p.For, () => model.Email)
            .AddChildContent("<input id=\"email\" class=\"form-control\" />"));

        // Assert: the label points at the input, as accessibility requires
        Assert.That(cut.Find("label[for=email]").TextContent, Is.EqualTo("E-mail"));
        Assert.That(cut.Find("input#email").GetAttribute("id"), Is.EqualTo(cut.Find("label").GetAttribute("for")));
    }

    [Test]
    public void FormField_OutsideAnEditForm_TiesTheLabelToTheInputWithoutAValidationMessage()
    {
        // Arrange: a plain GET form, such as the filter on /hold, has no EditContext (#1030)
        var model = new FieldModel();

        // Act
        IRenderedComponent<FormField<string>> cut = Render<FormField<string>>(parameters => parameters
            .Add(p => p.Id, "email")
            .Add(p => p.Label, "E-mail")
            .Add(p => p.For, () => model.Email)
            .AddChildContent("<input id=\"email\" class=\"form-control\" />"));

        // Assert
        Assert.That(cut.Find("label[for=email]").TextContent, Is.EqualTo("E-mail"));
        Assert.That(cut.FindAll("input#email"), Has.Count.EqualTo(1));
        Assert.That(cut.FindAll(".validation-message"), Is.Empty);
    }

    [Test]
    public void FormField_WithAValidationMessage_ShowsItNextToTheInput()
    {
        // Arrange
        var model = new FieldModel();
        var editContext = new EditContext(model);
        var messages = new ValidationMessageStore(editContext);
        messages.Add(() => model.Email, "Skriv din e-mail.");
        editContext.NotifyValidationStateChanged();

        // Act
        IRenderedComponent<FormField<string>> cut = Render<FormField<string>>(parameters => parameters
            .AddCascadingValue(editContext)
            .Add(p => p.Id, "email")
            .Add(p => p.Label, "E-mail")
            .Add(p => p.For, () => model.Email)
            .AddChildContent("<input id=\"email\" class=\"form-control\" />"));

        // Assert: the message is the input's next sibling, in the same form row
        Assert.That(
            cut.Find("div.mb-3 > input#email + .validation-message").TextContent.Trim(),
            Is.EqualTo("Skriv din e-mail."));
    }

    [Test]
    public void PageHeading_RendersAnH1()
    {
        // Act
        IRenderedComponent<PageHeading> cut = Render<PageHeading>(parameters => parameters
            .Add(p => p.Text, "Mit medlemskab"));

        // Assert: a page has exactly one h1
        Assert.That(cut.FindAll("h1"), Has.Count.EqualTo(1));
        Assert.That(cut.Find("h1").TextContent, Is.EqualTo("Mit medlemskab"));
    }

    [Test]
    public void LoadingText_RendersTheText()
    {
        // Act
        IRenderedComponent<LoadingText> cut = Render<LoadingText>(parameters => parameters
            .Add(p => p.Text, "Henter medlemskabet…"));

        // Assert
        Assert.That(cut.Find("p").TextContent, Is.EqualTo("Henter medlemskabet…"));
    }

    [Test]
    public void RowLabel_RendersTheVisibleTextThenTheRowInVisuallyHiddenText()
    {
        // Act
        IRenderedComponent<RowLabel> cut = Render<RowLabel>(parameters => parameters
            .Add(p => p.Text, "Book")
            .Add(p => p.Row, "Spinning 03-12-2026 17:30"));

        // Assert: the visible word comes first (WCAG 2.5.3), and the row is hidden from sight but read by a screen reader
        Assert.Multiple(() =>
        {
            Assert.That(cut.Markup, Does.StartWith("Book<span class=\"visually-hidden\">"));
            Assert.That(cut.Find("span.visually-hidden").TextContent, Is.EqualTo(" Spinning 03-12-2026 17:30"));
        });
    }

    [Test]
    public void EmptyState_RendersTheSentence()
    {
        // Act
        IRenderedComponent<EmptyState> cut = Render<EmptyState>(parameters => parameters
            .Add(p => p.Text, "Du har ingen bookinger endnu."));

        // Assert
        Assert.That(cut.Find("p").TextContent, Is.EqualTo("Du har ingen bookinger endnu."));
    }

    private sealed class FieldModel
    {
        public string Email { get; set; } = string.Empty;
    }
}
