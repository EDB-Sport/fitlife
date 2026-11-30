using Microsoft.AspNetCore.Components;

namespace MemberPortal.Web.Components.Shared;

/// <summary>The sentence a page shows when it has nothing to list (#728).</summary>
public partial class EmptyState
{
    /// <summary>What the page has none of.</summary>
    [Parameter, EditorRequired]
    public string Text { get; set; } = string.Empty;
}
