using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Clients.Membership;
using Microsoft.AspNetCore.Components;

namespace MemberPortal.Web.Components.Pages.Staff;

/// <summary>
/// Reads who is on one class session and shows it (#1024). Booking knows the member ids and Membership knows the names; the
/// portal puts them together, so neither service calls the other for it.
/// </summary>
/// <param name="bookingClient">Booking, through the gateway.</param>
/// <param name="membershipClient">Membership, through the gateway.</param>
public partial class ClassSessionParticipants(IBookingClient bookingClient, IMembershipClient membershipClient)
{
    /// <summary>The class session.</summary>
    [Parameter, EditorRequired]
    public Guid ClassSessionId { get; set; }

    private ParticipantsResponse Participants { get; set; } = new([], []);

    private IReadOnlyDictionary<Guid, string> Names { get; set; } = new Dictionary<Guid, string>();

    private string? ErrorSentence { get; set; }

    /// <inheritdoc />
    protected override async Task OnInitializedAsync()
    {
        try
        {
            Participants = await bookingClient.GetParticipantsAsync(ClassSessionId, CancellationToken.None).ConfigureAwait(false);
            Names = await membershipClient.GetNamesAsync(MemberIds(Participants), CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is BookingUnavailableException or MembershipUnavailableException)
        {
            ErrorSentence = StaffTexts.ParticipantsUnavailable;
        }
    }

    private static List<Guid> MemberIds(ParticipantsResponse participants)
    {
        return
        [
            .. participants.Reservations.Select(reservation => reservation.MemberId),
            .. participants.WaitlistEntries.Select(entry => entry.MemberId),
        ];
    }
}
