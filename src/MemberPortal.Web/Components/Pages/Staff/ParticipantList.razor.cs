using MemberPortal.Web.Clients.Booking;
using Microsoft.AspNetCore.Components;

namespace MemberPortal.Web.Components.Pages.Staff;

/// <summary>The names of who is on a class session: the reservations, then the waitlist in line (#1024). Only shows; reads nothing.</summary>
public partial class ParticipantList
{
    /// <summary>The member ids, from Booking.</summary>
    [Parameter, EditorRequired]
    public ParticipantsResponse Participants { get; set; } = new([], []);

    /// <summary>The names by member id, from Membership.</summary>
    [Parameter, EditorRequired]
    public IReadOnlyDictionary<Guid, string> Names { get; set; } = new Dictionary<Guid, string>();

    private string NameOf(Guid memberId)
    {
        return Names.GetValueOrDefault(memberId, StaffTexts.MemberWithoutName);
    }
}
