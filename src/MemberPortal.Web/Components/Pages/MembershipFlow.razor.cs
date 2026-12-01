using System.Globalization;
using System.Net;
using MemberPortal.Web.Authentication;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Membership;
using MemberPortal.Web.Components.Shared;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components;

namespace MemberPortal.Web.Components.Pages;

/// <summary>
/// The status page's Membership flow buttons (#720): join, pause from today for a week, end the pause and cancel, as the
/// logged-in demo account; Membership takes every role (ACCESS.md). Each answer is one line with Membership's HTTP status, its
/// <c>code</c> if any, and the sentence the portal shows for it. It uses the portal's own <see cref="IMembershipClient"/>, the
/// code path of the pages, and renders statically, as the status page does. Its words match the Booking buttons'
/// (<see cref="BookingFlow"/>).
/// </summary>
/// <param name="membership">Membership, through the gateway, with the token of the cookie.</param>
/// <param name="clock">Today's date for the pause, the UTC date as Membership counts it.</param>
public partial class MembershipFlow(IMembershipClient membership, TimeProvider clock)
{
    /// <summary>The line of a button pressed without a log-in; nothing is called.</summary>
    public const string LogInFirst = "Log ind som en demo-konto først.";

    // Membership's only code on joining's 409 (contracts/openapi/membershipservice.json); the client answers it as AlreadyAMember
    private const string AccountIsAlreadyAMember = "AccountIsAlreadyAMember";

    private const string Separator = " · ";

    // A pause of one week, today included
    private const int PauseDays = 7;

    private static readonly IReadOnlyList<Flow> Flows =
    [
        new("join", "Bliv medlem"),
        new("pause", "Pause"),
        new("end-pause", "Afslut pause"),
        new("cancel", "Opsig"),
    ];

    [CascadingParameter]
    private HttpContext? HttpContext { get; set; }

    private string? Result { get; set; }

    private async Task PressAsync(Flow flow)
    {
        if (!await IsLoggedInAsync().ConfigureAwait(false))
        {
            Result = LogInFirst;
            return;
        }

        try
        {
            Result = await RunAsync(flow.Key).ConfigureAwait(false);
        }
        catch (MembershipUnavailableException)
        {
            Result = BookingFlow.NoAnswer + Separator + ErrorSentences.Generic;
        }
    }

    private async Task<string> RunAsync(string flow)
    {
        switch (flow)
        {
            case "join":
                return JoinLine(await membership.JoinAsync(accessToken: null, CancellationToken.None).ConfigureAwait(false));
            case "pause":
                var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
                var pause = new PauseRequest(today, today.AddDays(PauseDays - 1));
                return Line(await membership.PauseAsync(pause, CancellationToken.None).ConfigureAwait(false), StatusSentence);
            case "end-pause":
                return Line(await membership.EndPauseAsync(CancellationToken.None).ConfigureAwait(false), StatusSentence);
            case "cancel":
                return Line(await membership.CancelAsync(CancellationToken.None).ConfigureAwait(false), LastTrainingDaySentence);
            default:
                throw new ArgumentOutOfRangeException(nameof(flow), flow, "No such flow button.");
        }
    }

    // The client gives the three answers of joining, each with one status (IMembershipClient.JoinAsync)
    private static string JoinLine(JoinMembershipAnswer answer)
    {
        return answer switch
        {
            JoinMembershipAnswer.Joined => Join(HttpStatusCode.Created, BookingFlow.AcceptedSentence),
            JoinMembershipAnswer.PaymentMissing => Join(HttpStatusCode.Created, ErrorSentences.JoinedButPaymentMissing),
            _ => Join(HttpStatusCode.Conflict, AccountIsAlreadyAMember, ErrorSentences.AlreadyAMember),
        };
    }

    private static string Line<T>(ClientResult<T> answer, Func<T, string> accepted)
    {
        if (answer.IsOk && answer.Value is { } value)
        {
            return Join(answer.Status, accepted(value));
        }

        if (answer.Code.Length > 0)
        {
            return Join(answer.Status, answer.Code, ErrorSentences.ForCode(answer.Code));
        }

        return Join(answer.Status, ErrorSentences.ForCode(answer.Code));
    }

    private static string StatusSentence(MyMembershipResponse membership)
    {
        return "Status: " + MembershipStatusText.InDanish(membership.MembershipStatus);
    }

    private static string LastTrainingDaySentence(DateOnly lastTrainingDay)
    {
        return "Sidste træningsdag: " + DanishDateTimeFormat.FormatDate(lastTrainingDay);
    }

    private static string Join(HttpStatusCode status, params string[] parts)
    {
        return string.Join(Separator, [((int)status).ToString(CultureInfo.InvariantCulture), .. parts]);
    }

    // A log-in as any demo account: the cookie has a token
    private async Task<bool> IsLoggedInAsync()
    {
        if (HttpContext is null)
        {
            return false;
        }

        return await HttpContext.GetTokenAsync(CookieAuthenticationDefaults.AuthenticationScheme, PortalAuthentication.AccessTokenName).ConfigureAwait(false) is not null;
    }

    private sealed record Flow(string Key, string Label);
}
