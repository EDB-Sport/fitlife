using System.Globalization;
using FitLife.Authentication;
using MemberPortal.Web.Authentication;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.DevTools;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components;

namespace MemberPortal.Web.Components.Pages;

/// <summary>
/// The status page's Booking flow buttons (#719): list the class schedule, reserve, join the waitlist and cancel the
/// reservation, as the logged-in demo Medlem, on the first class session of the schedule. Each answer is one line with
/// Booking's HTTP status, its <c>code</c> if any, and the sentence the portal shows for it. It uses the portal's own
/// <see cref="IBookingClient"/>, the code path of the pages, and renders statically, as the status page does.
/// </summary>
/// <param name="booking">Booking, through the gateway, with the token of the cookie.</param>
public partial class BookingFlow(IBookingClient booking)
{
    /// <summary>The line of a button pressed without a log-in that has the role Medlem; nothing is called.</summary>
    public const string LogInAsMedlemFirst = "Log ind som medlem først.";

    /// <summary>The sentence of an answer Booking accepted.</summary>
    public const string AcceptedSentence = "Det lykkedes.";

    /// <summary>Where the status code goes when Booking didn't answer.</summary>
    public const string NoAnswer = "ingen svar";

    /// <summary>The line when the class schedule has no class session to reserve, join or cancel.</summary>
    public const string NoClassSession = "Der er intet hold i holdplanen.";

    private const string Separator = " · ";

    private static readonly IReadOnlyList<Flow> Flows =
    [
        new("list", "List hold"),
        new("reserve", "Reserve"),
        new("join", "Join waitlist"),
        new("cancel", "Cancel"),
    ];

    [CascadingParameter]
    private HttpContext? HttpContext { get; set; }

    private string? Result { get; set; }

    private async Task PressAsync(Flow flow)
    {
        if (!await IsMedlemAsync().ConfigureAwait(false))
        {
            Result = LogInAsMedlemFirst;
            return;
        }

        try
        {
            Result = await RunAsync(flow.Key).ConfigureAwait(false);
        }
        catch (BookingUnavailableException)
        {
            Result = NoAnswer + Separator + ErrorSentences.Generic;
        }
    }

    private async Task<string> RunAsync(string flow)
    {
        IReadOnlyList<ClassSessionResponse> classSessions = await booking.GetClassSessionsAsync(CancellationToken.None).ConfigureAwait(false);
        if (string.Equals(flow, "list", StringComparison.Ordinal))
        {
            // GetClassSessionsAsync returns only on Booking's 200
            return string.Create(CultureInfo.InvariantCulture, $"200{Separator}{classSessions.Count} hold");
        }

        if (classSessions.FirstOrDefault(classSession => !classSession.IsCancelled) is not { } first)
        {
            return NoClassSession;
        }

        ClientResult<int?> answer = flow switch
        {
            "reserve" => await booking.ReserveAsync(first.Id, CancellationToken.None).ConfigureAwait(false),
            "join" => await booking.JoinWaitlistAsync(first.Id, CancellationToken.None).ConfigureAwait(false),
            "cancel" => await booking.CancelReservationAsync(first.Id, CancellationToken.None).ConfigureAwait(false),
            _ => throw new ArgumentOutOfRangeException(nameof(flow), flow, "No such flow button."),
        };
        return Line(answer);
    }

    private static string Line(ClientResult<int?> answer)
    {
        List<string> parts = [((int)answer.Status).ToString(CultureInfo.InvariantCulture)];
        if (!answer.IsOk && answer.Code.Length > 0)
        {
            parts.Add(answer.Code);
        }

        parts.Add(answer.IsOk ? AcceptedSentence : ErrorSentences.ForCode(answer.Code));
        return string.Join(Separator, parts);
    }

    // The cookie's token, read like the demo log-in reads it. Roles add up, so any token with Medlem may press
    private async Task<bool> IsMedlemAsync()
    {
        if (HttpContext is null)
        {
            return false;
        }

        string? accessToken = await HttpContext.GetTokenAsync(CookieAuthenticationDefaults.AuthenticationScheme, PortalAuthentication.AccessTokenName).ConfigureAwait(false);
        return accessToken is not null
            && TokenSummary.Read(accessToken) is { } summary
            && summary.Roles.Contains(FitLifeRoles.Medlem, StringComparer.Ordinal);
    }

    private sealed record Flow(string Key, string Label);
}
