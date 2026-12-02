namespace MemberPortal.Web.IntegrationTests;

/// <summary>
/// The helper that reads a form's field names from the page (#951), on the markup Blazor renders for an
/// <c>EditForm</c> with a <c>FormName</c> and bound inputs.
/// </summary>
[TestFixture]
public sealed class PortalFormsTests
{
    private const string Page = """
        <form method="post" name="log-ind">
            <input type="hidden" name="_handler" value="log-ind" />
            <input type="hidden" name="__RequestVerificationToken" value="token" />
            <input id="email" type="email" name="Fields.Email" value="" />
            <input id="password" type="password" name="Fields.Password" value="" />
            <button type="submit">Log ind</button>
        </form>
        """;

    [Test]
    public void FieldName_ReadsTheNameOfTheInputWithThatId()
    {
        Assert.That(PortalForms.FieldName(Page, "log-ind", "email"), Is.EqualTo("Fields.Email"));
    }

    [Test]
    public void FieldName_WhenTheFormDoesNotRenderThatId_Fails()
    {
        Assert.That(() => PortalForms.FieldName(Page, "log-ind", "form-email"), Throws.InstanceOf<AssertionException>());
    }

    [Test]
    public void FieldName_WhenThePageDoesNotRenderThatForm_Fails()
    {
        Assert.That(() => PortalForms.FieldName(Page, "log-in", "email"), Throws.InstanceOf<AssertionException>());
    }
}
