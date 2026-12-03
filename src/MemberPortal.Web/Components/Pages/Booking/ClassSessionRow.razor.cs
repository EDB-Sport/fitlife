using System.Globalization;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace MemberPortal.Web.Components.Pages.Booking;

/// <summary>
/// One class session on <c>/hold</c> (#205), and for a logged-in member its button (#207): "Tilmeld" while a seat is free,
/// "Skriv på venteliste" when the class session is full, none when it is cancelled or the member holds a seat on it (#1049). Booking decides whether it may; the page
/// shows its answer.
/// </summary>
public partial class ClassSessionRow
{
    /// <summary>Shown instead of the free seats when none is left.</summary>
    public const string FullText = "Fuldt hold";

    /// <summary>Shown instead of the free seats when the class session is cancelled (Hold aflyst).</summary>
    public const string CancelledText = "Aflyst";

    /// <summary>The class session the row shows.</summary>
    [Parameter]
    [EditorRequired]
    // ! Blazor sets an [EditorRequired] parameter before the first render, so it is never read as null.
    public ClassSessionResponse Session { get; set; } = null!;

    /// <summary>Shown instead of a button when the member holds a seat on the class session (#1049).</summary>
    public const string HoldsSeatText = "Du har en plads";

    /// <summary>Whether someone is logged in: only then the row has a button.</summary>
    [Parameter]
    public bool IsLoggedIn { get; set; }

    /// <summary>Whether the logged-in member holds a seat on the class session: then the row has no button (#1049).</summary>
    [Parameter]
    public bool HoldsSeat { get; set; }

    /// <summary>"Tilmeld" was pressed, with the class session's id.</summary>
    [Parameter]
    public EventCallback<Guid> OnBook { get; set; }

    /// <summary>"Skriv på venteliste" was pressed, with the class session's id.</summary>
    [Parameter]
    public EventCallback<Guid> OnJoinWaitlist { get; set; }

    private string Time => Session.StartTime.ToString("HH:mm", CultureInfo.InvariantCulture);

    // The class type and start a button or input label names, so two rows' buttons don't both read "Tilmeld" (#1123)
    private string RowText => ClassSessionRowText.For(Session.ClassTypeName, Session.StartTime);

    private bool CanBook => !HoldsSeat && !Session.IsCancelled && Session.FreeSeats > 0;

    private bool CanJoinWaitlist => !HoldsSeat && IsFull;

    private bool IsFull => !Session.IsCancelled && Session.FreeSeats <= 0;

    private string FreeSeats
    {
        get
        {
            if (Session.IsCancelled)
            {
                return CancelledText;
            }

            if (Session.FreeSeats <= 0)
            {
                return FullText;
            }

            return Session.FreeSeats.ToString(CultureInfo.InvariantCulture);
        }
    }

    // One form name per button and class session, so the posted form finds its own handler
    private string FormName(string action)
    {
        return $"{action}-{Session.Id}";
    }

    private Task BookAsync()
    {
        return OnBook.InvokeAsync(Session.Id);
    }

    private Task JoinWaitlistAsync()
    {
        return OnJoinWaitlist.InvokeAsync(Session.Id);
    }
}
