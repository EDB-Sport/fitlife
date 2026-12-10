using System.Globalization;
using FitLife.Authentication;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Clients.Membership;
using MemberPortal.Web.Components.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;

namespace MemberPortal.Web.Components.Pages.Staff;

/// <summary>
/// The staff page <c>/personale/mine-tider</c> (#1143): the upcoming class sessions the logged-in Træner leads, and who is on each.
/// Booking knows the member ids and Membership the names, as on <see cref="ClassSessionParticipants"/>; one call to each, however
/// many class sessions there are. Here the Træner also opens times for personal training, and removes one nobody has booked (#1144).
/// </summary>
/// <param name="myClassSessionsClient">Booking, through the gateway.</param>
/// <param name="bookingClient">Booking, through the gateway, with the cookie's token.</param>
/// <param name="membershipClient">Membership, through the gateway.</param>
[Authorize(Policy = FitLifePolicies.TraenerOrAdmin)]
public partial class MyClassSessions(IMyClassSessionsClient myClassSessionsClient, IBookingClient bookingClient, IMembershipClient membershipClient)
{
    private const string RemoveFormName = "fjern-tid";

    // The time whose "Fjern" was pressed: the button's value
    [SupplyParameterFromForm(FormName = RemoveFormName)]
    private Guid? RemoveClassSessionId { get; set; }

    // Null in a test without a log-in; the page's policy stops everyone else without one
    [CascadingParameter]
    private Task<AuthenticationState>? AuthenticationState { get; set; }

    private StaffAccount Staff { get; set; } = new(AccountId: null, IsAdmin: false);

    private IReadOnlyList<MyClassSessionResponse>? Mine { get; set; }

    private IEnumerable<IGrouping<DateTime, MyClassSessionResponse>> Days => (Mine ?? []).GroupBy(led => DanishTime.Of(led.ClassSession.StartTime).Date);

    private IReadOnlyDictionary<Guid, string> Names { get; set; } = new Dictionary<Guid, string>();

    // The name on the latest of the Træner's class sessions, so it needn't be written each time
    private string? OwnName => Mine is [.., var latest] ? latest.ClassSession.InstructorName : null;

    private string? ConfirmationSentence { get; set; }

    private string? ErrorSentence { get; set; }

    /// <inheritdoc />
    protected override async Task OnInitializedAsync()
    {
        if (AuthenticationState is not null)
        {
            Staff = StaffAccount.Of((await AuthenticationState.ConfigureAwait(false)).User);
        }

        await LoadAsync().ConfigureAwait(false);
    }

    private async Task LoadAsync()
    {
        try
        {
            Mine = await myClassSessionsClient.GetMyClassSessionsAsync(CancellationToken.None).ConfigureAwait(false);
            Names = await membershipClient.GetNamesAsync([.. Mine.SelectMany(led => led.Participants.MemberIds())], CancellationToken.None).ConfigureAwait(false);
        }
        catch (BookingUnavailableException)
        {
            ErrorSentence = StaffTexts.Unavailable;
        }
        catch (MembershipUnavailableException)
        {
            // The times are still worth showing
            ErrorSentence = StaffTexts.NamesUnavailable;
        }
    }

    private static string Seats(MyClassSessionResponse led)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{led.Participants.Reservations.Count} af {led.ClassSession.Capacity}");
    }

    // Who has the one seat of a time, or null when it is free
    private string? BookedBy(MyClassSessionResponse led)
    {
        if (led.Participants.Reservations is not [var reservation, ..])
        {
            return null;
        }

        return Names.GetValueOrDefault(reservation.MemberId, StaffTexts.MemberWithoutName);
    }

    // "Fjern": the time is cancelled in Booking, which also tells a member who booked it at the same moment
    private async Task RemoveAsync()
    {
        if (RemoveClassSessionId is not Guid classSessionId)
        {
            ErrorSentence = ErrorSentences.Generic;
            return;
        }

        try
        {
            ClientResult<int?> answer = await bookingClient.CancelClassSessionAsync(classSessionId, CancellationToken.None).ConfigureAwait(false);
            if (!answer.IsOk)
            {
                ErrorSentence = StaffTexts.ForCode(answer.Code);
                return;
            }
        }
        catch (BookingUnavailableException)
        {
            ErrorSentence = ErrorSentences.Generic;
            return;
        }

        ConfirmationSentence = StaffTexts.TimeRemoved;
        await LoadAsync().ConfigureAwait(false);
    }
}
