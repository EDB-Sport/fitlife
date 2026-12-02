using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Membership;
using MemberPortal.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace MemberPortal.Web.Components.Pages.Membership;

/// <summary>The member's choice on <c>/mit-medlemskab</c>: whether others on the same class session see the first name (#1145).</summary>
/// <param name="membership">Membership, through the gateway, with the cookie's token.</param>
public partial class FirstNameChoice(INameVisibilityClient membership)
{
    /// <summary>The choice as Membership has it.</summary>
    [Parameter, EditorRequired]
    public bool ShowsFirstName { get; set; }

    private bool IsShown { get; set; }

    private string? ConfirmationSentence { get; set; }

    private string? ErrorSentence { get; set; }

    private string Sentence
    {
        get
        {
            if (IsShown)
            {
                return MembershipTexts.FirstNameIsShown;
            }

            return MembershipTexts.FirstNameIsHidden;
        }
    }

    /// <inheritdoc />
    protected override void OnInitialized()
    {
        IsShown = ShowsFirstName;
    }

    // The new choice and its confirmation, or the generic sentence and the choice as it was
    private async Task ChooseAsync(bool visible)
    {
        ClientResult<int?> answer;
        try
        {
            answer = await membership.ChooseAsync(visible, CancellationToken.None).ConfigureAwait(false);
        }
        catch (MembershipUnavailableException)
        {
            ErrorSentence = ErrorSentences.Generic;
            return;
        }

        if (!answer.IsOk)
        {
            ErrorSentence = ErrorSentences.Generic;
            return;
        }

        IsShown = visible;
        ConfirmationSentence = Confirmation(visible);
    }

    private static string Confirmation(bool visible)
    {
        if (visible)
        {
            return MembershipTexts.FirstNameShown;
        }

        return MembershipTexts.FirstNameHidden;
    }
}
