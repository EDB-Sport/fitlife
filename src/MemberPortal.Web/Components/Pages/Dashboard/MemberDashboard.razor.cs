using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Clients.Membership;

namespace MemberPortal.Web.Components.Pages.Dashboard;

/// <summary>
/// The logged-in member's front page (#735): the membership's status as on <c>/mit-medlemskab</c>, the first three
/// reservations and links to <c>/hold</c>, <c>/mine-bookinger</c> and <c>/mit-medlemskab</c>. <see cref="Home"/> shows it
/// in place of the home page when someone is logged in. A failed read shows its own sentence, and the other part still
/// shows. An account that isn't a member (Booking answers 403, or Membership has no membership) sees only
/// <see cref="NotAMemberSentence"/> (decision O14). It renders statically, like the pages it summarises.
/// </summary>
/// <param name="membershipClient">Membership, through the gateway, with the cookie's token.</param>
/// <param name="bookingClient">Booking, through the gateway, with the cookie's token.</param>
public partial class MemberDashboard(IMembershipClient membershipClient, IBookingClient bookingClient)
{
    /// <summary>Shown alone when the account is not a member: Booking answers 403, or Membership has no membership.</summary>
    public const string NotAMemberSentence = "Du skal være medlem.";

    /// <summary>Shown under "Mine næste bookinger" when there are none.</summary>
    public const string NoReservationsSentence = "Du har ingen bookinger.";

    /// <summary>Shown when the membership can't be fetched.</summary>
    public const string MembershipUnavailableSentence = "Vi kan ikke hente dit medlemskab lige nu. Prøv igen om lidt.";

    /// <summary>Shown when the reservations can't be fetched.</summary>
    public const string ReservationsUnavailableSentence = "Vi kan ikke hente dine bookinger lige nu. Prøv igen om lidt.";

    // How many reservations the dashboard shows; the rest are on /mine-bookinger
    private const int ShownReservations = 3;

    private MyMembershipResponse? Membership { get; set; }

    private IReadOnlyList<MyReservationResponse> NextReservations { get; set; } = [];

    private bool IsNotAMember { get; set; }

    private string? MembershipErrorSentence { get; set; }

    private string? ReservationsErrorSentence { get; set; }

    /// <inheritdoc />
    protected override async Task OnInitializedAsync()
    {
        bool hasMembership = await LoadMembershipAsync().ConfigureAwait(false);
        bool mayBook = await LoadReservationsAsync().ConfigureAwait(false);
        IsNotAMember = !hasMembership || !mayBook;
    }

    // False when Membership has no membership for the account (404); a failed read is not a no
    private async Task<bool> LoadMembershipAsync()
    {
        try
        {
            Membership = await membershipClient.GetMyMembershipAsync(CancellationToken.None).ConfigureAwait(false);
            return Membership is not null;
        }
        catch (MembershipUnavailableException)
        {
            MembershipErrorSentence = MembershipUnavailableSentence;
            return true;
        }
    }

    // False when Booking answers 403: the account has no Medlem role; a failed read is not a no
    private async Task<bool> LoadReservationsAsync()
    {
        try
        {
            MyReservationsResponse bookings = await bookingClient.GetMyReservationsAsync(CancellationToken.None).ConfigureAwait(false);
            NextReservations = bookings.Reservations.Take(ShownReservations).ToList();
            return true;
        }
        catch (BookingForbiddenException)
        {
            return false;
        }
        catch (BookingUnavailableException)
        {
            ReservationsErrorSentence = ReservationsUnavailableSentence;
            return true;
        }
    }
}
