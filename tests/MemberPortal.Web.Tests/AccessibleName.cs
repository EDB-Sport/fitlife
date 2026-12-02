using AngleSharp.Dom;

namespace MemberPortal.Web.Tests;

/// <summary>
/// The accessible name a screen reader reads for an element (#1123): its text with the whitespace collapsed, as a
/// browser computes it for a button or a label with no <c>aria-label</c>. Visually hidden text counts, because only
/// clipping keeps it off the screen.
/// </summary>
internal static class AccessibleName
{
    /// <summary>The element's text, whitespace collapsed to single spaces and trimmed.</summary>
    /// <param name="element">The button or label.</param>
    /// <returns>The name, such as <c>Book Spinning 01-12-2026 17:30</c>.</returns>
    public static string Of(IElement element)
    {
        return string.Join(' ', element.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>The text the screen shows: the element's text with its <c>visually-hidden</c> descendants left out.</summary>
    /// <param name="element">The button.</param>
    /// <returns>The visible text, such as <c>Book</c>.</returns>
    public static string VisibleOf(IElement element)
    {
        return string.Concat(element.ChildNodes
            .Where(node => node.NodeType == NodeType.Text || (node is IElement child && !child.ClassList.Contains("visually-hidden")))
            .Select(node => node.TextContent)).Trim();
    }
}
