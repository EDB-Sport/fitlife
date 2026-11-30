using Microsoft.AspNetCore.Components;

namespace MemberPortal.Web.Components.Shared;

/// <summary>An answer the page shows: success with <c>role="status"</c>, or an error with <c>role="alert"</c> (#728).</summary>
public partial class Alert
{
    /// <summary>Success or error; it decides the Bootstrap class and the ARIA role.</summary>
    [Parameter]
    public AlertKind Kind { get; set; } = AlertKind.Error;

    /// <summary>The sentence the page shows.</summary>
    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    private string CssClass => Kind == AlertKind.Success ? "alert alert-success" : "alert alert-danger";

    private string Role => Kind == AlertKind.Success ? "status" : "alert";
}
