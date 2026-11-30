using FitLife.Authentication;
using MemberPortal.Web.Clients.Booking;
using Microsoft.AspNetCore.Authorization;

namespace MemberPortal.Web.Components.Pages.Staff;

/// <summary>The page <c>/personale/hold</c> (#739).</summary>
/// <param name="bookingClient">Booking, through the gateway, with the cookie's token.</param>
[Authorize(Policy = FitLifePolicies.TraenerOrAdmin)]
public partial class StaffClassSessions(IBookingClient bookingClient)
{
    private IBookingClient BookingClient { get; } = bookingClient;
}
