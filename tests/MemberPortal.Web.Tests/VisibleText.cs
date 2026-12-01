using AngleSharp.Html.Parser;

namespace MemberPortal.Web.Tests;

/// <summary>
/// The text a person can read on a rendered page, with the markup's attributes left out (#986). A page never shows an
/// attribute's value, so a random per-render attribute such as
/// <c>blazor:elementReference="3fd1a672-a500-4e82-b89c-044e47373f0e"</c> must not fail a check for a leaked status code.
/// </summary>
internal static class VisibleText
{
    /// <summary>The page text of <paramref name="markup"/>, without any attribute's value.</summary>
    /// <param name="markup">The rendered markup, as bUnit's <c>Markup</c> gives it.</param>
    /// <returns>The text between the tags.</returns>
    public static string Of(string markup)
    {
        return new HtmlParser().ParseDocument(markup).DocumentElement.TextContent;
    }
}
