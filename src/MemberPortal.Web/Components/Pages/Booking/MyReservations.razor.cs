using System.Net;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Components.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;

namespace MemberPortal.Web.Components.Pages.Booking;

/// <summary>
/// The page <c>/mine-bookinger</c> (#208): the logged-in member's upcoming reservations and waitlist entries. "Afmeld"
/// cancels a reservation and "Forlad ventelisten" leaves a waitlist; who gets a freed seat is Booking's. It renders
/// statically, because the <see cref="MemberPortal.Web.Clients.BearerTokenHandler"/> needs the request's <c>HttpContext</c>.
/// There is one form per action, always rendered, and each button posts its class session's id: the form must be on the
/// page of the POST that submits it, even when the reservation is gone by then.
/// </summary>
/// <param name="bookingClient">Booking, through the gateway, with the cookie's token.</param>
[Authorize]
public partial class MyReservations(IBookingClient bookingClient)
{
    /// <summary>Shown when the list can't be fetched.</summary>
    public const string UnavailableSentence = "Vi kan ikke hente dine bookinger lige nu. Prøv igen om lidt.";

    /// <summary>Shown when Booking answers 403: a staff-only account has no reservations of its own.</summary>
    public const string NotAMemberSentence = "Du skal være medlem for at se dine bookinger.";

    /// <summary>Shown under "Bookinger" when there are none.</summary>
    public const string NoReservationsSentence = "Du har ingen bookinger.";

    /// <summary>Shown under "Venteliste" when there are none.</summary>
    public const string NoWaitlistEntriesSentence = "Du står ikke på nogen venteliste.";

    /// <summary>Shown when "Afmeld" worked.</summary>
    public const string CancelledSentence = "Din booking er afmeldt.";

    /// <summary>Shown when "Afmeld" found no reservation (404).</summary>
    public const string NoReservationSentence = "Du har ingen booking på det hold.";

    /// <summary>Shown when "Forlad ventelisten" worked.</summary>
    public const string LeftWaitlistSentence = "Du står ikke længere på ventelisten.";

    /// <summary>Shown when "Forlad ventelisten" found no waitlist entry (404).</summary>
    public const string NoWaitlistEntrySentence = "Du står ikke på ventelisten til det hold.";

    /// <summary>The link that shows who else is on the class session (#1145).</summary>
    public const string ShowOthersText = "Vis andre på holdet";

    /// <summary>The link that hides them again.</summary>
    public const string HideOthersText = "Skjul andre på holdet";

    /// <summary>The form "Afmeld" posts.</summary>
    public const string CancelFormName = "afmeld";

    /// <summary>The form "Forlad ventelisten" posts.</summary>
    public const string LeaveFormName = "forlad-venteliste";

    // The class session whose "Afmeld" was pressed: the button's value
    [SupplyParameterFromForm(FormName = CancelFormName)]
    private Guid? CancelClassSessionId { get; set; }

    // The class session whose "Forlad ventelisten" was pressed: the button's value
    [SupplyParameterFromForm(FormName = LeaveFormName)]
    private Guid? LeaveClassSessionId { get; set; }

    // The class session whose "Vis andre på holdet" was followed (#1145)
    [SupplyParameterFromQuery(Name = "vis")]
    private Guid? ShownClassSessionId { get; set; }

    private MyReservationsResponse? Bookings { get; set; }

    private string? ErrorSentence { get; set; }

    private string? ConfirmationSentence { get; set; }

    /// <inheritdoc />
    protected override Task OnInitializedAsync()
    {
        return LoadAsync();
    }

    private static string When(DateTimeOffset startsAt)
    {
        // As Booking sends it, with no time zone conversion (the runtime image has no time zone data)
        return DanishDateTimeFormat.Format(startsAt.DateTime);
    }

    // The class type and start the row's button names, so two rows' buttons don't both read "Afmeld" (#1123)
    private static string RowText(MyReservationResponse reservation)
    {
        return ClassSessionRowText.For(reservation.ClassTypeName, reservation.StartsAt);
    }

    // The class type and start the row's button names, so two rows' buttons don't both read "Forlad ventelisten" (#1123)
    private static string RowText(MyWaitlistEntryResponse entry)
    {
        return ClassSessionRowText.For(entry.ClassTypeName, entry.StartsAt);
    }

    private string OthersLink(Guid classSessionId)
    {
        if (classSessionId == ShownClassSessionId)
        {
            return $"/mine-bookinger#hold-{classSessionId}";
        }

        return $"/mine-bookinger?vis={classSessionId}#hold-{classSessionId}";
    }

    private string OthersLinkText(Guid classSessionId)
    {
        if (classSessionId == ShownClassSessionId)
        {
            return HideOthersText;
        }

        return ShowOthersText;
    }

    private async Task LoadAsync()
    {
        try
        {
            Bookings = await bookingClient.GetMyReservationsAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (BookingForbiddenException)
        {
            Bookings = null;
            ErrorSentence = NotAMemberSentence;
        }
        catch (BookingUnavailableException)
        {
            Bookings = null;
            ErrorSentence = UnavailableSentence;
        }
    }

    // "Afmeld": the confirmation and the list again; or the sentence for Booking's no
    private async Task CancelAsync()
    {
        if (CancelClassSessionId is not Guid classSessionId)
        {
            ErrorSentence = ErrorSentences.Generic;
            return;
        }

        ClientResult<int?>? answer = await AnswerOfAsync(client => client.CancelReservationAsync(classSessionId, CancellationToken.None), NoReservationSentence).ConfigureAwait(false);
        if (answer is not null)
        {
            ConfirmationSentence = CancelledSentence;
            await LoadAsync().ConfigureAwait(false);
        }
    }

    // "Forlad ventelisten": the confirmation and the list again; or the sentence for Booking's no
    private async Task LeaveWaitlistAsync()
    {
        if (LeaveClassSessionId is not Guid classSessionId)
        {
            ErrorSentence = ErrorSentences.Generic;
            return;
        }

        ClientResult<int?>? answer = await AnswerOfAsync(client => client.LeaveWaitlistAsync(classSessionId, CancellationToken.None), NoWaitlistEntrySentence).ConfigureAwait(false);
        if (answer is not null)
        {
            ConfirmationSentence = LeftWaitlistSentence;
            await LoadAsync().ConfigureAwait(false);
        }
    }

    // Booking's yes, or null with the sentence set: the 404 sentence, the code's sentence, or the generic one
    private async Task<ClientResult<int?>?> AnswerOfAsync(Func<IBookingClient, Task<ClientResult<int?>>> call, string notFoundSentence)
    {
        ClientResult<int?> answer;
        try
        {
            answer = await call(bookingClient).ConfigureAwait(false);
        }
        catch (BookingUnavailableException)
        {
            ErrorSentence = ErrorSentences.Generic;
            return null;
        }

        if (answer.IsOk)
        {
            return answer;
        }

        if (answer.Status == HttpStatusCode.NotFound)
        {
            ErrorSentence = notFoundSentence;
            return null;
        }

        ErrorSentence = ErrorSentences.ForCode(answer.Code);
        return null;
    }
}
