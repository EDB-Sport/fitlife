using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Clients.Membership;
using Microsoft.AspNetCore.Components;

namespace MemberPortal.Web.Components.Pages.Booking;

/// <summary>
/// Reads who else is on one class session and shows it (#1145). Booking knows the member ids and Membership knows the first
/// names; the portal puts them together, so neither service calls the other for it.
/// </summary>
/// <param name="booking">Booking, through the gateway.</param>
/// <param name="membership">Membership, through the gateway.</param>
public partial class OtherMembers(IOtherMembersClient booking, INameVisibilityClient membership)
{
    /// <summary>Shown when Booking or Membership can't be reached.</summary>
    public const string UnavailableSentence = "Vi kan ikke hente de andre på holdet lige nu. Prøv igen om lidt.";

    /// <summary>Shown when nobody else has a reservation.</summary>
    public const string AloneSentence = "Du er den eneste på holdet indtil videre.";

    /// <summary>The class session.</summary>
    [Parameter, EditorRequired]
    public Guid ClassSessionId { get; set; }

    /// <summary>Whether the member asked to see them. When false, nobody is looked up and nothing is shown.</summary>
    [Parameter, EditorRequired]
    public bool IsOpen { get; set; }

    private IReadOnlyList<string> FirstNames { get; set; } = [];

    // How many of the others don't show their first name
    private int Hidden { get; set; }

    private string? ErrorSentence { get; set; }

    private string AndMore => $"og {Hidden} {OtherOrOthers}";

    private string WithoutNames
    {
        get
        {
            if (Hidden == 0)
            {
                return AloneSentence;
            }

            return $"{Hidden} {OtherOrOthers} på holdet";
        }
    }

    private string OtherOrOthers
    {
        get
        {
            if (Hidden == 1)
            {
                return "anden";
            }

            return "andre";
        }
    }

    /// <inheritdoc />
    protected override async Task OnInitializedAsync()
    {
        if (!IsOpen)
        {
            return;
        }

        try
        {
            IReadOnlyList<Guid> others = await booking.GetOtherMembersAsync(ClassSessionId, CancellationToken.None).ConfigureAwait(false);
            if (others.Count > 0)
            {
                FirstNames = await membership.GetFirstNamesAsync(others, CancellationToken.None).ConfigureAwait(false);
            }

            Hidden = others.Count - FirstNames.Count;
        }
        catch (Exception exception) when (exception is BookingUnavailableException or MembershipUnavailableException)
        {
            ErrorSentence = UnavailableSentence;
        }
    }
}
