using MemberPortal.Web.Clients.Booking;
using Microsoft.AspNetCore.Components;

namespace MemberPortal.Web.Components.Pages.Staff;

/// <summary>One time for personal training on <c>/personale/mine-tider</c> (#1144). "Fjern" posts the page's form.</summary>
public partial class MyPersonalTraining
{
    /// <summary>The time.</summary>
    [Parameter, EditorRequired]
    public required ClassSessionResponse ClassSession { get; set; }

    /// <summary>Who has booked the time, or <see langword="null"/> when it is free.</summary>
    [Parameter, EditorRequired]
    public string? MemberName { get; set; }

    /// <summary>The page's form that removes a time.</summary>
    [Parameter, EditorRequired]
    public string? RemoveFormName { get; set; }

    /// <summary>The field of that form the time's id is posted in.</summary>
    [Parameter, EditorRequired]
    public string? RemoveFieldName { get; set; }
}
