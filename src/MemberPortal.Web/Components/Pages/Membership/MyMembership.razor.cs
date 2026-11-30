using System.ComponentModel.DataAnnotations;
using System.Globalization;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Membership;
using MemberPortal.Web.Components.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;

namespace MemberPortal.Web.Components.Pages.Membership;

/// <summary>
/// The page <c>/mit-medlemskab</c> (#624): the logged-in member's membership type, start date and status, "Betal nu"
/// (#535), pausing and ending the pause (#211), and cancelling with a confirmation (#210). Every rule about the dates
/// is Membership's. It renders statically, because the <see cref="MemberPortal.Web.Clients.BearerTokenHandler"/> needs
/// the request's <see cref="HttpContext"/>.
/// </summary>
/// <param name="membershipClient">Membership, through the gateway, with the cookie's token.</param>
[Authorize]
public partial class MyMembership(IMembershipClient membershipClient)
{
    /// <summary>Shown when the account has not joined; the page adds the link to <c>/bliv-medlem</c>.</summary>
    public const string NotAMemberSentence = "Du er ikke medlem endnu.";

    /// <summary>Shown when the missing fee is paid (#535).</summary>
    public const string PaymentReceivedSentence = "Din betaling er modtaget.";

    /// <summary>Shown when the pause is set (#211).</summary>
    public const string PausedSentence = "Dit medlemskab er sat på pause.";

    /// <summary>Shown when the pause is ended (#211).</summary>
    public const string PauseEndedSentence = "Din pause er afsluttet.";

    // MembershipStatus in contracts/openapi/membershipservice.json
    private const string PaymentMissing = "PaymentMissing";
    private const string Active = "Active";
    private const string Paused = "Paused";

    private MyMembershipResponse? Membership { get; set; }

    private string? ErrorSentence { get; set; }

    private string? ConfirmationSentence { get; set; }

    // Membership answered 404: the account has not joined
    private bool IsNotAMember { get; set; }

    // "Opsig medlemskab" opened the confirmation, and the member has not confirmed yet (#210). It only shows or hides
    // the two forms: both must be in the render tree on the POST that submits one, because static SSR builds a new
    // component instance for every request.
    private bool IsConfirmingCancellation { get; set; }

    // Set from the posted form; null on a GET, and then PauseFields makes an empty one
    [SupplyParameterFromForm(FormName = "pause")]
    private PauseForm? PauseFormValues { get; set; }

    private PauseForm PauseFields => PauseFormValues ??= new PauseForm();

    /// <inheritdoc />
    protected override async Task OnInitializedAsync()
    {
        try
        {
            Membership = await membershipClient.GetMyMembershipAsync(CancellationToken.None).ConfigureAwait(false);
            IsNotAMember = Membership is null;
        }
        catch (MembershipUnavailableException)
        {
            ErrorSentence = ErrorSentences.Generic;
        }
    }

    private static string StartDate(MyMembershipResponse membership)
    {
        return DanishDateTimeFormat.FormatDate(membership.StartDate);
    }

    private static string Status(MyMembershipResponse membership)
    {
        return MembershipStatusText.InDanish(membership.MembershipStatus);
    }

    private static bool CanPay(MyMembershipResponse membership)
    {
        return string.Equals(membership.MembershipStatus, PaymentMissing, StringComparison.Ordinal);
    }

    // "Betal nu": the membership from the answer, or the code's sentence and the membership as it was
    private async Task PayAsync()
    {
        ClientResult<MyMembershipResponse> answer;
        try
        {
            answer = await membershipClient.PayAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (MembershipUnavailableException)
        {
            ErrorSentence = ErrorSentences.Generic;
            return;
        }

        if (answer is not { IsOk: true, Value: MyMembershipResponse membership })
        {
            ErrorSentence = ErrorSentences.ForCode(answer.Code);
            return;
        }

        Membership = membership;
        ConfirmationSentence = PaymentReceivedSentence;
    }

    private static bool CanPause(MyMembershipResponse membership)
    {
        return string.Equals(membership.MembershipStatus, Active, StringComparison.Ordinal);
    }

    private static string Day(DateOnly day)
    {
        return day.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture);
    }

    // A pause period from Membership (GET /members/me sends it since #637), or the status Pause
    private static bool CanEndPause(MyMembershipResponse membership)
    {
        return membership.PausedFrom is not null || string.Equals(membership.MembershipStatus, Paused, StringComparison.Ordinal);
    }

    // "Sæt på pause": the form's validation has checked that both days are filled in, and nothing else
    private async Task PauseAsync()
    {
        var request = new PauseRequest(PauseFields.From.GetValueOrDefault(), PauseFields.To.GetValueOrDefault());
        await ShowPauseAnswerAsync(() => membershipClient.PauseAsync(request, CancellationToken.None), PausedSentence).ConfigureAwait(false);
    }

    private async Task EndPauseAsync()
    {
        await ShowPauseAnswerAsync(() => membershipClient.EndPauseAsync(CancellationToken.None), PauseEndedSentence).ConfigureAwait(false);
    }

    // The membership from the answer and the confirmation, or the code's sentence and the membership as it was
    private async Task ShowPauseAnswerAsync(Func<Task<ClientResult<MyMembershipResponse>>> call, string confirmation)
    {
        ClientResult<MyMembershipResponse> answer;
        try
        {
            answer = await call().ConfigureAwait(false);
        }
        catch (MembershipUnavailableException)
        {
            ErrorSentence = ErrorSentences.Generic;
            return;
        }

        if (answer is not { IsOk: true, Value: MyMembershipResponse membership })
        {
            ErrorSentence = ErrorSentences.ForCode(answer.Code);
            return;
        }

        Membership = membership;
        ConfirmationSentence = confirmation;
    }

    // "Opsig medlemskab": only opens the confirmation, so one click never cancels the membership
    private void OpenCancellation()
    {
        IsConfirmingCancellation = true;
    }

    // "Bekræft opsigelse": the answer names the last training day, or the code's sentence and the membership as it was
    private async Task CancelAsync()
    {
        ClientResult<DateOnly> answer;
        try
        {
            answer = await membershipClient.CancelAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (MembershipUnavailableException)
        {
            ErrorSentence = ErrorSentences.Generic;
            return;
        }

        if (answer is not { IsOk: true, Value: DateOnly lastTrainingDay } || Membership is not MyMembershipResponse membership)
        {
            ErrorSentence = ErrorSentences.ForCode(answer.Code);
            return;
        }

        // The last training day also hides the cancellation button: the membership is cancelled now
        Membership = membership with { LastTrainingDay = lastTrainingDay };
        ConfirmationSentence = CancelledSentence(lastTrainingDay);
        IsConfirmingCancellation = false;
    }

    private static string CancelledSentence(DateOnly lastTrainingDay)
    {
        return $"Dit medlemskab er opsagt. Sidste træningsdag er {Day(lastTrainingDay)}.";
    }

    /// <summary>The fields of the pause form: both days must be filled in.</summary>
    internal sealed class PauseForm
    {
        [Required(ErrorMessage = "Vælg den første dag i pausen.")]
        public DateOnly? From { get; set; }

        [Required(ErrorMessage = "Vælg den sidste dag i pausen.")]
        public DateOnly? To { get; set; }
    }
}
