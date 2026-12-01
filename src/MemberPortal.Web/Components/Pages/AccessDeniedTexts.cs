namespace MemberPortal.Web.Components.Pages;

/// <summary>
/// The Danish sentences of <c>/ingen-adgang</c> (#896), the page a logged-in person sees on a page their role doesn't give
/// them, such as a Medlem on a staff page.
/// </summary>
public static class AccessDeniedTexts
{
    /// <summary>The page's heading.</summary>
    public const string Heading = "Ingen adgang";

    /// <summary>The page's one sentence.</summary>
    public const string Sentence = "Du har ikke adgang til den side, du prøvede at åbne.";

    /// <summary>The link back to the person's dashboard.</summary>
    public const string BackLink = "Gå til dit overblik";
}
