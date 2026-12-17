using System.ComponentModel.DataAnnotations;
using System.Globalization;
using FitLife.Health;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Membership;
using MemberPortal.Web.Components.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;

namespace MemberPortal.Web.Components.Pages.Membership;

/// <summary>
/// The page <c>/mit-medlemskab</c> (#624): the logged-in member's membership type, start date and status, "Betal nu"
/// (#535), pausing and ending the pause (#211), and cancelling with a confirmation (#210). Every rule about the dates
/// is Membership's, the Betalingsfrist too (#1023): the page only compares it with today. It renders statically, because the <see cref="MemberPortal.Web.Clients.BearerTokenHandler"/> needs
/// the request's <see cref="HttpContext"/>.
/// </summary>
/// <param name="membershipClient">Membership, through the gateway, with the cookie's token.</param>
/// <param name="clock">Today, to tell whether the Betalingsfrist Membership answers has passed (#1023).</param>
[Authorize]
public partial class MyMembership(IMembershipClient membershipClient, TimeProvider clock)
{
    // MembershipStatus in contracts/openapi/membershipservice.json
    private const string PaymentMissing = "PaymentMissing";
    private const string Active = "Active";
    private const string Paused = "Paused";
    private const string Ended = "Ended";

    // How many months the pause form offers to start in (#1108)
    private const int MonthsOffered = 12;

    private static readonly string[] DanishMonthNames =
        ["januar", "februar", "marts", "april", "maj", "juni", "juli", "august", "september", "oktober", "november", "december"];

    private MyMembershipResponse? Membership { get; set; }

    private string? ErrorSentence { get; set; }

    private string? ConfirmationSentence { get; set; }

    // Membership answered 404: the account has not joined
    private bool IsNotAMember { get; set; }

    // "Opsig medlemskab" opened the confirmation, and the member has not confirmed yet (#210). It only shows or hides
    // the two forms: both must be in the render tree on the POST that submits one, because static SSR builds a new
    // component instance for every request.
    private bool IsConfirmingCancellation { get; set; }

    // True after "Træk opsigelsen tilbage", until it is confirmed (#1292), as IsConfirmingCancellation
    private bool IsConfirmingWithdrawal { get; set; }

    // Set from the posted form, whose inputs are named after PauseFields (#892); null on a GET, and then PauseFields makes an empty one
    [SupplyParameterFromForm(FormName = "pause", Name = nameof(PauseFields))]
    private PauseForm? PauseFormValues { get; set; }

    private PauseForm PauseFields => PauseFormValues ??= new PauseForm();

    /// <inheritdoc />
    protected override async Task OnInitializedAsync()
    {
        try
        {
            Membership = await ReadMembershipAsync().ConfigureAwait(false);
            IsNotAMember = Membership is null;
        }
        catch (MembershipUnavailableException)
        {
            ErrorSentence = ErrorSentences.Generic;
        }
    }

    // Before the Betalingsfrist: pay before it; from that day on (Membership's PaymentDeadlinePassed, on the UTC date) the places are freed
    private string PaymentDeadlineSentence(DateOnly paymentDeadline)
    {
        string day = DanishDateTimeFormat.FormatDate(paymentDeadline);
        DateOnly today = DanishDate.Today(clock); // Membership's today (#1295)
        if (today < paymentDeadline)
        {
            return MembershipTexts.PaymentDeadline(day);
        }

        return MembershipTexts.PaymentDeadlinePassed(day);
    }

    private Task<MyMembershipResponse?> ReadMembershipAsync()
    {
        return membershipClient.GetMyMembershipAsync(CancellationToken.None);
    }

    private static string StartDate(MyMembershipResponse membership)
    {
        return DanishDateTimeFormat.FormatDate(membership.StartDate);
    }

    private static string Status(MyMembershipResponse membership)
    {
        return MembershipStatusText.InDanish(membership.MembershipStatus);
    }

    private static bool HasEnded(MyMembershipResponse membership)
    {
        return string.Equals(membership.MembershipStatus, Ended, StringComparison.Ordinal);
    }

    private static bool CanPay(MyMembershipResponse membership)
    {
        // Betaling mangler, or what Membership says is owed: an Opsagt membership with a declined charge (#920)
        return membership.OwesFee || string.Equals(membership.MembershipStatus, PaymentMissing, StringComparison.Ordinal);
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
            ErrorSentence = ErrorSentences.ForMembershipCode(answer.Code);
            return;
        }

        Membership = membership;
        ConfirmationSentence = MembershipTexts.PaymentReceived;
    }

    // Membership's name for the Personalemedlemskab (#1140)
    private static bool IsStaffMembership(MyMembershipResponse membership)
    {
        return string.Equals(membership.MembershipType, "Staff", StringComparison.Ordinal);
    }

    // Staff's free membership gets its Danish name (#1140); any other type is shown by Membership's name, as before
    private static string TypeText(MyMembershipResponse membership)
    {
        if (IsStaffMembership(membership))
        {
            return MembershipTexts.StaffMembershipType;
        }

        return membership.MembershipType;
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

    // The months the form offers (#1108): from next month, on the UTC date as Membership's today, for a year. Membership checks the rule
    private IEnumerable<DateOnly> PauseMonths()
    {
        DateOnly today = DanishDate.Today(clock); // Membership's today (#1295)
        DateOnly nextMonth = new DateOnly(today.Year, today.Month, 1).AddMonths(1);
        return Enumerable.Range(0, MonthsOffered).Select(nextMonth.AddMonths);
    }

    // A month as Danes say it, e.g. "december 2026"; not from a culture, the runtime image has none
    private static string MonthText(DateOnly month)
    {
        return $"{DanishMonthNames[month.Month - 1]} {month.Year.ToString(CultureInfo.InvariantCulture)}";
    }

    // "Sæt på pause": whole months, from the 1st of the chosen month to the last day of the last month (#1108). The form's
    // validation has checked that both fields are filled in and that there is at least one month, and nothing else
    private async Task PauseAsync()
    {
        DateOnly from = PauseFields.FromMonth.GetValueOrDefault();
        var request = new PauseRequest(from, from.AddMonths(PauseFields.Months.GetValueOrDefault()).AddDays(-1));
        await ShowMembershipAnswerAsync(() => membershipClient.PauseAsync(request, CancellationToken.None), MembershipTexts.Paused).ConfigureAwait(false);
    }

    private async Task EndPauseAsync()
    {
        await ShowMembershipAnswerAsync(() => membershipClient.EndPauseAsync(CancellationToken.None), MembershipTexts.PauseEnded).ConfigureAwait(false);
    }

    // The membership from the answer and the confirmation, or the code's sentence and the membership as it was: a pause,
    // its end and taking a cancellation back all answer with the membership
    private async Task ShowMembershipAnswerAsync(Func<Task<ClientResult<MyMembershipResponse>>> call, string confirmation)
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
            ErrorSentence = ErrorSentences.ForMembershipCode(answer.Code);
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

    // "Bekræft opsigelse": the confirmation names the last training day and the membership is read again, or the code's sentence
    // and the membership as it was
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

        if (answer is not { IsOk: true, Value: DateOnly lastTrainingDay })
        {
            ErrorSentence = ErrorSentences.ForMembershipCode(answer.Code);
            return;
        }

        ConfirmationSentence = CancelledSentence(lastTrainingDay);
        IsConfirmingCancellation = false;

        // The status and the actions are Membership's, so the page reads them again instead of changing the old answer (#895)
        try
        {
            Membership = await ReadMembershipAsync().ConfigureAwait(false);
        }
        catch (MembershipUnavailableException)
        {
            // The cancellation succeeded: show its confirmation alone, never the status from before it
            Membership = null;
        }
    }

    // Opsagt, or a Betaling mangler that was cancelled, until the last training day: Afsluttet can't take it back (#1292)
    private static bool CanWithdrawCancellation(MyMembershipResponse membership)
    {
        return membership.LastTrainingDay is not null && !HasEnded(membership);
    }

    // "Træk opsigelsen tilbage": only opens the confirmation, so one click never changes the membership
    private void OpenWithdrawal()
    {
        IsConfirmingWithdrawal = true;
    }

    private async Task WithdrawCancellationAsync()
    {
        await ShowMembershipAnswerAsync(() => membershipClient.WithdrawCancellationAsync(CancellationToken.None), MembershipTexts.CancellationWithdrawn).ConfigureAwait(false);
    }

    private static string CancelledSentence(DateOnly lastTrainingDay)
    {
        return MembershipTexts.Cancelled(Day(lastTrainingDay));
    }

    /// <summary>
    /// The fields of the pause form (#1108): the first month, and how many whole months, at least one and at most
    /// <see cref="MaxPauseMonths"/>, the longest pause Membership keeps (#1275), so a number past the calendar never
    /// reaches the date arithmetic.
    /// </summary>
    internal sealed class PauseForm
    {
        [Required(ErrorMessage = MembershipTexts.PauseFromMonthRequired)]
        public DateOnly? FromMonth { get; set; }

        [Required(ErrorMessage = MembershipTexts.PauseMonthsRequired)]
        [Range(1, int.MaxValue, ErrorMessage = MembershipTexts.PauseAtLeastOneMonth)]
        [AtMost(MaxPauseMonths, ErrorMessage = MembershipTexts.PauseAtMostThreeMonths)]
        public int? Months { get; set; }

        // The longest pause Membership keeps, 3 whole months in a row (#1275, decided in #1125)
        private const int MaxPauseMonths = 3;
    }
}
