namespace MemberPortal.Web.Tests;

/// <summary>
/// The page text the error tests look in for a leaked status code or exception text (#986): the markup's visible
/// text, never its attributes. A random per-render attribute such as
/// <c>blazor:elementReference="3fd1a672-a500-4e82-b89c-044e47373f0e"</c> can contain "500" without the page showing it,
/// so a whole-markup check fails at random.
/// </summary>
public sealed class VisibleTextTests
{
    [Test]
    public void Of_WithTheStatusCodeInThePageText_ShowsIt()
    {
        // Arrange: the generic sentence plus the status code a page would leak
        const string Markup = """<div role="alert">Det lykkedes ikke. Prøv igen om lidt. Identity answered 500.</div>""";

        // Act
        string text = VisibleText.Of(Markup);

        // Assert: the page-text check sees the code, so Does.Not.Contain("500") fails on a page that leaks it
        Assert.That(text, Does.Contain("500"));
    }

    [Test]
    public void Of_With500OnlyInsideAnAttributeValue_LeavesItOut()
    {
        // Arrange: the per-render id that made NotificationLog_WhenIdentityIsUnreachable_ShowsTheSentence flake
        const string Markup = """<div blazor:elementReference="3fd1a672-a500-4e82-b89c-044e47373f0e" role="alert">Det lykkedes ikke. Prøv igen om lidt.</div>""";

        // Act
        string text = VisibleText.Of(Markup);

        // Assert: an attribute's value is not page text, so Does.Not.Contain("500") passes
        Assert.That(text, Does.Not.Contain("500"));
    }

    [Test]
    public void Of_WithTheExceptionTextInThePageText_ShowsIt()
    {
        // Arrange: the exception text the tests also keep off the page
        const string Markup = """<div role="alert">Det lykkedes ikke. Prøv igen om lidt. System.InvalidOperationException</div>""";

        // Act
        string text = VisibleText.Of(Markup);

        // Assert: the page-text check sees the exception text, so Does.Not.Contain("Exception") fails on a page that leaks it
        Assert.That(text, Does.Contain("Exception"));
    }
}
