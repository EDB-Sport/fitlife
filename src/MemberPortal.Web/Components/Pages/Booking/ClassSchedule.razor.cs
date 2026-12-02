using System.Globalization;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Booking;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;

namespace MemberPortal.Web.Components.Pages.Booking;

/// <summary>
/// The page <c>/hold</c> (#205): the upcoming class sessions day by day, for anyone, without logging in. The filter is a
/// GET form, so the page renders statically. The centres in the filter come from Booking's answer: no endpoint lists them.
/// <c>startTime</c> is shown as Booking sends it, with no time zone conversion (the runtime image has no culture data).
/// A logged-in member reserves a seat or joins the waitlist from it (#207): each button is a form that posts, because the
/// <see cref="MemberPortal.Web.Clients.BearerTokenHandler"/> needs the request's <c>HttpContext</c>. Booking decides; the page shows its answer as a sentence.
/// </summary>
/// <param name="bookingClient">Booking, through the gateway.</param>
public partial class ClassSchedule(IBookingClient bookingClient)
{
    /// <summary>Shown when Booking answers an error, or nothing.</summary>
    public const string UnavailableSentence = "Vi kan ikke hente holdene lige nu. Prøv igen om lidt.";

    /// <summary>Shown when there is no class session to show.</summary>
    public const string EmptySentence = "Der er ingen hold at vise.";

    /// <summary>Shown when Booking gave the member a seat (#207).</summary>
    public const string ReservedSentence = "Du har en plads på holdet.";

    /// <summary>Shown when the member is on the waitlist and Booking sent no position.</summary>
    public const string OnTheWaitlistSentence = "Du står på ventelisten.";

    [CascadingParameter]
    private Task<AuthenticationState>? AuthenticationState { get; set; }

    [SupplyParameterFromQuery(Name = "centerId")]
    private Guid? CenterId { get; set; }

    private string? ErrorSentence { get; set; }

    // Booking's answer to Book or Skriv på venteliste: the schedule stays on the page
    private string? BookingSentence { get; set; }

    private string? ConfirmationSentence { get; set; }

    private bool IsLoggedIn { get; set; }

    // The class sessions the logged-in member holds a seat on: their rows have no button (#1049)
    private IReadOnlySet<Guid> HeldClassSessions { get; set; } = new HashSet<Guid>();

    private IReadOnlyList<ScheduleCenter> Centers { get; set; } = [];

    private IReadOnlyList<ScheduleDay> Days { get; set; } = [];

    /// <inheritdoc />
    protected override async Task OnInitializedAsync()
    {
        if (AuthenticationState is not null)
        {
            AuthenticationState state = await AuthenticationState.ConfigureAwait(false);
            IsLoggedIn = state.User.Identity?.IsAuthenticated == true;
        }

        await LoadAsync().ConfigureAwait(false);
    }

    private async Task LoadAsync()
    {
        IReadOnlyList<ClassSessionResponse> sessions;
        try
        {
            sessions = await bookingClient.GetClassSessionsAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (BookingUnavailableException)
        {
            ErrorSentence = UnavailableSentence;
            return;
        }

        Centers = [.. sessions.DistinctBy(session => session.CenterId).Select(session => new ScheduleCenter(session.CenterId, session.CenterName))];
        Days = [.. sessions
            .Where(session => CenterId is null || session.CenterId == CenterId)
            .GroupBy(session => session.StartTime.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture), StringComparer.Ordinal)
            .Select(day => new ScheduleDay(day.Key, [.. day]))];

        if (IsLoggedIn)
        {
            HeldClassSessions = await HeldClassSessionsAsync().ConfigureAwait(false);
        }
    }

    // The member's seats, from the same call as /mine-bookinger. Without an answer (a staff-only account, or no answer) the
    // rows keep their buttons: Booking still decides when one is pressed
    private async Task<IReadOnlySet<Guid>> HeldClassSessionsAsync()
    {
        try
        {
            MyReservationsResponse mine = await bookingClient.GetMyReservationsAsync(CancellationToken.None).ConfigureAwait(false);
            return mine.Reservations.Select(reservation => reservation.ClassSessionId).ToHashSet();
        }
        catch (Exception exception) when (exception is BookingForbiddenException or BookingUnavailableException)
        {
            return new HashSet<Guid>();
        }
    }

    private static string WaitlistSentence(int? position)
    {
        if (position is null)
        {
            return OnTheWaitlistSentence;
        }

        return string.Create(CultureInfo.InvariantCulture, $"Du står på ventelisten som nummer {position}.");
    }

    // "Book": the seat, then today's schedule again; or the code's sentence
    private async Task BookAsync(Guid classSessionId)
    {
        ClientResult<int?>? answer = await AnswerOfAsync(client => client.ReserveAsync(classSessionId, CancellationToken.None)).ConfigureAwait(false);
        if (answer is { IsOk: true })
        {
            ConfirmationSentence = ReservedSentence;
            await LoadAsync().ConfigureAwait(false);
        }
    }

    // "Skriv på venteliste": the place on the waitlist; or the code's sentence
    private async Task JoinWaitlistAsync(Guid classSessionId)
    {
        ClientResult<int?>? answer = await AnswerOfAsync(client => client.JoinWaitlistAsync(classSessionId, CancellationToken.None)).ConfigureAwait(false);
        if (answer is { IsOk: true })
        {
            ConfirmationSentence = WaitlistSentence(answer.Value);
            await LoadAsync().ConfigureAwait(false);
        }
    }

    // Booking's answer, or null with the sentence set when Booking said no or didn't answer
    private async Task<ClientResult<int?>?> AnswerOfAsync(Func<IBookingClient, Task<ClientResult<int?>>> call)
    {
        ClientResult<int?> answer;
        try
        {
            answer = await call(bookingClient).ConfigureAwait(false);
        }
        catch (BookingUnavailableException)
        {
            BookingSentence = ErrorSentences.Generic;
            return null;
        }

        if (!answer.IsOk)
        {
            BookingSentence = ErrorSentences.ForCode(answer.Code);
            return null;
        }

        return answer;
    }

    private bool IsChosen(ScheduleCenter center)
    {
        return center.Id == CenterId;
    }

    /// <summary>One centre in the filter.</summary>
    private sealed record ScheduleCenter(Guid Id, string Name);

    /// <summary>One day of the schedule, <c>dd-MM-yyyy</c>, with its class sessions in Booking's order.</summary>
    private sealed record ScheduleDay(string Date, IReadOnlyList<ClassSessionResponse> ClassSessions);
}
