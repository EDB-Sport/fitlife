using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Clients.Membership;

namespace MemberPortal.Web.Components.Pages.Dashboard;

/// <summary>The logged-in member's front page (#735). Not built yet.</summary>
/// <param name="membershipClient">Membership, through the gateway, with the cookie's token.</param>
/// <param name="bookingClient">Booking, through the gateway, with the cookie's token.</param>
public partial class MemberDashboard(IMembershipClient membershipClient, IBookingClient bookingClient)
{
    /// <summary>Shown alone when the account is not a member: Booking answers 403, or Membership has no membership.</summary>
    public const string NotAMemberSentence = "Du skal være medlem.";

    /// <summary>Shown under "Mine bookinger" when there are none.</summary>
    public const string NoReservationsSentence = "Du har ingen bookinger.";

    /// <summary>Shown when the membership can't be fetched.</summary>
    public const string MembershipUnavailableSentence = "Vi kan ikke hente dit medlemskab lige nu. Prøv igen om lidt.";

    /// <summary>Shown when the reservations can't be fetched.</summary>
    public const string ReservationsUnavailableSentence = "Vi kan ikke hente dine bookinger lige nu. Prøv igen om lidt.";

    private IMembershipClient MembershipClient { get; } = membershipClient;

    private IBookingClient BookingClient { get; } = bookingClient;
}
