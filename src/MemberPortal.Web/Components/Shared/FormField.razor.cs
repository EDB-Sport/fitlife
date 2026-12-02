using System.Linq.Expressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;

namespace MemberPortal.Web.Components.Shared;

/// <summary>
/// A labelled input with its validation message, the form row the pages share (#728). Outside an <c>EditForm</c>, such as the
/// GET filter on <c>/hold</c>, there is no validation, so it shows only the label and the input (#1030).
/// </summary>
/// <typeparam name="TValue">The field's type, so the validation message watches the right field.</typeparam>
public partial class FormField<TValue>
{
    /// <summary>The id the label points at; the input inside uses the same id.</summary>
    [Parameter, EditorRequired]
    public string Id { get; set; } = string.Empty;

    /// <summary>The visible label.</summary>
    [Parameter, EditorRequired]
    public string Label { get; set; } = string.Empty;

    /// <summary>The field's value, for its validation message.</summary>
    [Parameter, EditorRequired]
    public Expression<Func<TValue>>? For { get; set; }

    // The EditForm's context; null in a plain form, which has no validation message
    [CascadingParameter]
    private EditContext? EditContext { get; set; }

    /// <summary>The input, for example an <c>InputText</c> whose id is <see cref="Id"/>.</summary>
    [Parameter, EditorRequired]
    public RenderFragment? ChildContent { get; set; }
}
