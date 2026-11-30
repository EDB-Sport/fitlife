using Microsoft.AspNetCore.Components;

namespace MemberPortal.Web.Components.Shared;

/// <summary>A page's one <c>h1</c>, with the spacing the pages share (#728).</summary>
public partial class PageHeading
{
    /// <summary>The heading's text.</summary>
    [Parameter, EditorRequired]
    public string Text { get; set; } = string.Empty;
}
