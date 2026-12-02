using System.Globalization;
using FitLife.Authentication;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Clients.Membership;
using Microsoft.AspNetCore.Authorization;

namespace MemberPortal.Web.Components.Pages.Staff;

/// <summary>
/// The staff page <c>/personale/mine-tider</c> (#1143): the upcoming class sessions the logged-in Træner leads, and who is on each.
/// Booking knows the member ids and Membership the names, as on <see cref="ClassSessionParticipants"/>; one call to each, however
/// many class sessions there are.
/// </summary>
/// <param name="myClassSessionsClient">Booking, through the gateway.</param>
/// <param name="membershipClient">Membership, through the gateway.</param>
[Authorize(Policy = FitLifePolicies.TraenerOrAdmin)]
public partial class MyClassSessions(IMyClassSessionsClient myClassSessionsClient, IMembershipClient membershipClient)
{
    private IReadOnlyList<MyClassSessionResponse>? Mine { get; set; }

    private IReadOnlyDictionary<Guid, string> Names { get; set; } = new Dictionary<Guid, string>();

    private string? ErrorSentence { get; set; }

    /// <inheritdoc />
    protected override async Task OnInitializedAsync()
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
}
