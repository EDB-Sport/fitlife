using System.Globalization;
using FitLife.Health;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;

namespace MemberPortal.Web.Components.Pages.Booking;

/// <summary>
/// The page <c>/hold</c> (#205): the upcoming class sessions day by day, for anyone, without logging in. The period is a
/// window of 28 days, today and the next 27 or the days its <c>from</c> names (#1205), one week at a time. The filter is a
/// GET form, so the page renders statically. The centres and the class types in the filter (#1030) come from Booking's answer: no
/// endpoint lists them, so the page asks for the period's class sessions and filters them itself.
/// <c>startTime</c> is shown in Danish time (<see cref="DanishTime"/>, #1336), and "today" is the Danish date.
/// A logged-in member reserves a seat or joins the waitlist from it (#207): each button is a form that posts, because the
/// <see cref="MemberPortal.Web.Clients.BearerTokenHandler"/> needs the request's <c>HttpContext</c>. Booking decides; the page shows its answer as a sentence.
/// </summary>
/// <param name="bookingClient">Booking, through the gateway.</param>
/// <param name="clock">Tells today, which the period starts at.</param>
public partial class ClassSchedule(IBookingClient bookingClient, TimeProvider clock)
{
    /// <summary>The days the page shows at once: the same 28 days a member can reserve ahead (#1205).</summary>
    public const int DaysInThePeriod = 28;

    private const int DaysInAWeek = 7;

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

    [SupplyParameterFromQuery(Name = "classTypeId")]
    private Guid? ClassTypeId { get; set; }

    // The period's first day as yyyy-MM-dd; a value that isn't a day, or is before today, starts the period at today
    [SupplyParameterFromQuery(Name = "from")]
    private string? FromQuery { get; set; }

    // The class session whose row is open: the "Vis holdoplysninger" link's query (#1105)
    [SupplyParameterFromQuery(Name = "vis")]
    private Guid? ShownClassSessionId { get; set; }

    /// <summary>The period's first day: today, or the day <c>from</c> names when it is later.</summary>
    private DateOnly PeriodFrom { get; set; }

    /// <summary>The period's last day: 27 days after <see cref="PeriodFrom"/>.</summary>
    private DateOnly PeriodTo { get; set; }

    /// <summary>Today, which the period starts at, and which it can't move back past.</summary>
    private DateOnly Today { get; set; }

    /// <summary>The period as the filter form sends it back: <c>yyyy-MM-dd</c>.</summary>
    private string PeriodFromValue => PeriodFrom.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>The period's days as the days below show them, <c>dd-MM-yyyy</c>.</summary>
    private string PeriodLabel => string.Create(CultureInfo.InvariantCulture, $"{PeriodFrom:dd-MM-yyyy} – {PeriodTo:dd-MM-yyyy}");

    /// <summary>Whether the period has moved past today, so there is a week to go back to.</summary>
    private bool HasPreviousPeriod => PeriodFrom > Today;

    private string? ErrorSentence { get; set; }

    // Booking's answer to Tilmeld or Skriv på venteliste: the schedule stays on the page
    private string? BookingSentence { get; set; }

    private string? ConfirmationSentence { get; set; }

    private bool IsLoggedIn { get; set; }

    // The class sessions the logged-in member holds a seat on: their rows have no button (#1049)
    private IReadOnlySet<Guid> HeldClassSessions { get; set; } = new HashSet<Guid>();

    private IReadOnlyList<ScheduleChoice> Centers { get; set; } = [];

    private IReadOnlyList<ScheduleChoice> ClassTypes { get; set; } = [];

    private IReadOnlyList<ScheduleDay> Days { get; set; } = [];

    /// <inheritdoc />
    protected override async Task OnInitializedAsync()
    {
        Today = DanishDate.Today(clock);
        PeriodFrom = Today;
        if (DateOnly.TryParse(FromQuery, CultureInfo.InvariantCulture, out DateOnly askedFrom) && askedFrom > Today)
        {
            PeriodFrom = askedFrom;
        }

        PeriodTo = PeriodFrom.AddDays(DaysInThePeriod - 1);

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
            // Personal training has its own page (#1144)
            sessions = [.. (await bookingClient.GetClassSessionsAsync(PeriodFrom, PeriodTo, CancellationToken.None).ConfigureAwait(false)).Where(session => !session.IsPersonalTraining)];
        }
        catch (BookingUnavailableException)
        {
            ErrorSentence = UnavailableSentence;
            return;
        }

        // In number order, Center 1 first (#1102): the answer is in time order, which put Center 1 last
        Centers = [.. sessions
            .DistinctBy(session => session.CenterId)
            .Select(session => new ScheduleChoice(session.CenterId, session.CenterName))
            .OrderBy(center => NameWithoutNumber(center.Name), StringComparer.OrdinalIgnoreCase)
            .ThenBy(center => NumberAtTheEnd(center.Name))];
        ClassTypes = [.. sessions.DistinctBy(session => session.ClassTypeId).Select(session => new ScheduleChoice(session.ClassTypeId, session.ClassTypeName))];
        Days = [.. sessions
            .Where(session => CenterId is null || session.CenterId == CenterId)
            .Where(session => ClassTypeId is null || session.ClassTypeId == ClassTypeId)
            .GroupBy(session => DanishTime.Of(session.StartTime).ToString("dd-MM-yyyy", CultureInfo.InvariantCulture), StringComparer.Ordinal)
            .Select(day => new ScheduleDay(day.Key, [.. day]))];

        if (IsLoggedIn)
        {
            HeldClassSessions = await HeldClassSessionsAsync().ConfigureAwait(false);
        }
    }

    // The member's seats, from the same call as /mine-hold. Without an answer (a staff-only account, or no answer) the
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

    // The period a week forward: a link, not a button, because the page is static (ADR 003)
    private string NextPeriodLink()
    {
        return PeriodLink(PeriodFrom.AddDays(DaysInAWeek));
    }

    // The period a week back, but not before today: nothing before it can be shown
    private string PreviousPeriodLink()
    {
        DateOnly earlier = PeriodFrom.AddDays(-DaysInAWeek);
        if (earlier < Today)
        {
            earlier = Today;
        }

        return PeriodLink(earlier);
    }

    // The page's address for a period that starts on a day, with the filter kept
    private string PeriodLink(DateOnly from)
    {
        var query = new List<string>(3) { $"from={from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}" };
        if (CenterId is Guid centerId)
        {
            query.Add($"centerId={centerId}");
        }

        if (ClassTypeId is Guid classTypeId)
        {
            query.Add($"classTypeId={classTypeId}");
        }

        return $"hold?{string.Join("&", query)}";
    }

    // "Vis holdoplysninger": a page request, so the row opens without a script (#1105). The link keeps the filter's
    // choices, the period (#1205) and returns to the row; following it again closes the row.
    private string DetailsHref(Guid classSessionId)
    {
        List<string> query = [];
        if (HasPreviousPeriod)
        {
            query.Add($"from={PeriodFromValue}");
        }

        if (CenterId is not null)
        {
            query.Add($"centerId={CenterId}");
        }

        if (ClassTypeId is not null)
        {
            query.Add($"classTypeId={ClassTypeId}");
        }

        if (classSessionId != ShownClassSessionId)
        {
            query.Add($"vis={classSessionId}");
        }

        string page;
        if (query.Count == 0)
        {
            page = "/hold";
        }
        else
        {
            page = $"/hold?{string.Join("&", query)}";
        }

        return $"{page}#hold-{classSessionId}";
    }

    // "Center 10" without its number, "Center ". Not a culture's numeric ordering: the container runs without ICU
    private static string NameWithoutNumber(string name)
    {
        return name.TrimEnd("0123456789".ToCharArray());
    }

    // 10 for "Center 10", and 0 for a name that doesn't end in a number
    private static long NumberAtTheEnd(string name)
    {
        string digits = name[NameWithoutNumber(name).Length..];
        if (digits.Length is 0 or > 18)
        {
            return 0;
        }

        return long.Parse(digits, CultureInfo.InvariantCulture);
    }

    private static string WaitlistSentence(int? position)
    {
        if (position is null)
        {
            return OnTheWaitlistSentence;
        }

        return string.Create(CultureInfo.InvariantCulture, $"Du står på ventelisten som nummer {position}.");
    }

    // "Tilmeld": the seat, then today's schedule again; or the code's sentence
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

    /// <summary>One centre or class type in the filter.</summary>
    private sealed record ScheduleChoice(Guid Id, string Name);

    /// <summary>One day of the schedule, <c>dd-MM-yyyy</c>, with its class sessions in Booking's order.</summary>
    private sealed record ScheduleDay(string Date, IReadOnlyList<ClassSessionResponse> ClassSessions);
}
