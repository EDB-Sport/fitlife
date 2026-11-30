using Microsoft.AspNetCore.Components;

namespace MemberPortal.Web.Components.Shared;

/// <summary>The sentence a page shows while it waits for a service (#728).</summary>
public partial class LoadingText
{
    /// <summary>What the page is waiting for.</summary>
    [Parameter, EditorRequired]
    public string Text { get; set; } = string.Empty;
}
