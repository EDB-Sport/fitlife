using System.Globalization;
using FitLife.Health;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Booking;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.WebUtilities;

namespace MemberPortal.Web.Components.Pages.Booking;

/// <summary>
/// The page <c>/personlig-traening</c> (#1144): the free times for personal training, for anyone. The person chooses a trainer, a
/// centre, a day and a time, and a logged-in member books it. Every choice is in the address, so the page renders statically and
/// works without a script. Booking decides when "Tilmeld" is pressed; the page shows its answer as a sentence.
/// Times are shown as Booking sends them, as on <see cref="ClassSchedule"/>.
/// </summary>
/// <param name="bookingClient">Booking, through the gateway.</param>
public partial class PersonalTrainingTimes(IBookingClient bookingClient)
{
    /// <summary>The page's heading.</summary>
    public const string Heading = "Personlig træning";

    /// <summary>Shown when Booking answers an error, or nothing.</summary>
    public const string UnavailableSentence = "Vi kan ikke hente tiderne lige nu. Prøv igen om lidt.";

    /// <summary>Shown when no trainer has a free time.</summary>
    public const string NoTimesSentence = "Der er ingen ledige tider lige nu.";

    /// <summary>Shown when there are free times, but none with the chosen trainer in the chosen centre.</summary>
    public const string NoMatchSentence = "Der er ingen ledige tider, der passer. Vælg en anden træner eller et andet center.";

    /// <summary>Shown in place of the chosen time before one is chosen.</summary>
    public const string ChooseSentence = "Vælg en tid for at tilmelde dig.";

    /// <summary>Shown when the chosen time is taken, removed or past.</summary>
    public const string GoneSentence = "Tiden er ikke længere ledig. Vælg en anden.";

    /// <summary>Booking's <c>TooFarAhead</c>.</summary>
    public const string TooFarAheadSentence = "Tiden kan først tilmeldes 4 uger før.";

    /// <summary>Booking's <c>MemberAlreadyHasReservation</c>.</summary>
    public const string AlreadyBookedSentence = "Du er allerede tilmeldt tiden.";

    /// <summary>Shown when Booking reserved the time.</summary>
    public const string BookedSentence = "Du er tilmeldt personlig træning.";

    /// <summary>The form "Tilmeld" posts.</summary>
    public const string BookFormName = "book-tid";

    private const string DayFormat = "yyyy-MM-dd";

    [CascadingParameter]
    private Task<AuthenticationState>? AuthenticationState { get; set; }

    [SupplyParameterFromQuery(Name = "traener")]
    private string? Trainer { get; set; }

    [SupplyParameterFromQuery(Name = "center")]
    private Guid? CenterId { get; set; }

    // Text, so an address with something else than a date shows the first day
    [SupplyParameterFromQuery(Name = "dag")]
    private string? DayText { get; set; }

    [SupplyParameterFromQuery(Name = "tid")]
    private Guid? TimeId { get; set; }

    private bool IsLoggedIn { get; set; }

    private bool IsBooked { get; set; }

    private string? ErrorSentence { get; set; }

    // Null until Booking has answered
    private IReadOnlyList<ClassSessionResponse>? FreeTimes { get; set; }

    private IReadOnlyList<TimeChoice> Trainers { get; set; } = [];

    private IReadOnlyList<TimeChoice> Centers { get; set; } = [];

    // The free times with the chosen trainer in the chosen centre
    private IReadOnlyList<ClassSessionResponse> MatchingTimes { get; set; } = [];

    private IReadOnlyList<DateOnly> Days { get; set; } = [];

    private DateOnly ShownDay { get; set; }

    private ClassSessionResponse? Chosen { get; set; }

    /// <inheritdoc />
    protected override async Task OnInitializedAsync()
    {
        if (AuthenticationState is not null)
        {
            AuthenticationState state = await AuthenticationState.ConfigureAwait(false);
            IsLoggedIn = state.User.Identity?.IsAuthenticated == true;
        }

        await LoadAsync().ConfigureAwait(false);
        if (TimeId is not null && Chosen is null && FreeTimes is not null)
        {
            ErrorSentence = GoneSentence;
        }
    }

    private async Task LoadAsync()
    {
        try
        {
            IReadOnlyList<ClassSessionResponse> sessions = await bookingClient.GetClassSessionsAsync(from: null, until: null, CancellationToken.None).ConfigureAwait(false);
            FreeTimes = [.. sessions.Where(session => session.IsPersonalTraining && !session.IsCancelled && session.FreeSeats > 0)];
        }
        catch (BookingUnavailableException)
        {
            ErrorSentence = UnavailableSentence;
            return;
        }

        Choose(FreeTimes);
    }

    // What the address chooses among the free times; a day without free times gives the first day that has one
    private void Choose(IReadOnlyList<ClassSessionResponse> freeTimes)
    {
        Trainers = Choices(freeTimes.Select(time => new TimeChoice(TrainerKey(time), time.InstructorName)));
        Centers = Choices(freeTimes.Select(time => new TimeChoice(time.CenterId.ToString(), time.CenterName)));
        MatchingTimes = [.. freeTimes
            .Where(time => string.IsNullOrEmpty(Trainer) || string.Equals(TrainerKey(time), Trainer, StringComparison.Ordinal))
            .Where(time => CenterId is null || time.CenterId == CenterId)
            .OrderBy(time => time.StartTime)];
        Days = [.. MatchingTimes.Select(DayOf).Distinct()];
        Chosen = MatchingTimes.FirstOrDefault(time => time.Id == TimeId);

        if (Chosen is not null)
        {
            ShownDay = DayOf(Chosen);
        }
        else if (DateOnly.TryParseExact(DayText, DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly day) && Days.Contains(day))
        {
            ShownDay = day;
        }
        else if (Days.Count > 0)
        {
            ShownDay = Days[0];
        }
    }

    private static IReadOnlyList<TimeChoice> Choices(IEnumerable<TimeChoice> choices)
    {
        return [.. choices.DistinctBy(choice => choice.Key, StringComparer.Ordinal).OrderBy(choice => choice.Name, StringComparer.OrdinalIgnoreCase)];
    }

    // The account, or the name for a time without one, so two trainers with the same name stay apart
    private static string TrainerKey(ClassSessionResponse time)
    {
        return time.InstructorAccountId ?? time.InstructorName;
    }

    private static DateOnly DayOf(ClassSessionResponse time)
    {
        return DanishDate.Of(time.StartTime);
    }

    private IEnumerable<IGrouping<string, ClassSessionResponse>> TimesOfTheDay()
    {
        return MatchingTimes.Where(time => DayOf(time) == ShownDay).GroupBy(time => $"{time.InstructorName}, {time.CenterName}", StringComparer.Ordinal);
    }

    // The page's address with a day and a time, and the trainer and the centre as they are
    private string Link(DateOnly day, Guid? timeId)
    {
        string address = QueryHelpers.AddQueryString("/personlig-traening", new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["traener"] = Trainer,
            ["center"] = CenterId?.ToString(),
            ["dag"] = day.ToString(DayFormat, CultureInfo.InvariantCulture),
            ["tid"] = timeId?.ToString(),
        });
        if (timeId is null)
        {
            return address;
        }

        return address + "#valgt";
    }

    // aria-current is left out where the link isn't the chosen one
    private static string? Current(bool isCurrent, string value)
    {
        if (!isCurrent)
        {
            return null;
        }

        return value;
    }

    // "Tilmeld": the time in the address
    private async Task BookAsync()
    {
        ErrorSentence = null;
        if (TimeId is not Guid timeId)
        {
            ErrorSentence = GoneSentence;
            return;
        }

        try
        {
            ClientResult<int?> answer = await bookingClient.ReserveAsync(timeId, CancellationToken.None).ConfigureAwait(false);
            if (!answer.IsOk)
            {
                ErrorSentence = SentenceFor(answer.Code);
                return;
            }
        }
        catch (BookingUnavailableException)
        {
            ErrorSentence = ErrorSentences.Generic;
            return;
        }

        IsBooked = true;
        await LoadAsync().ConfigureAwait(false);
    }

    private static string SentenceFor(string code)
    {
        return code switch
        {
            "ClassSessionFull" or "ClassSessionCancelled" or "ClassSessionNotFound" or "ClassSessionStarted" => GoneSentence,
            "TooFarAhead" => TooFarAheadSentence,
            "MemberAlreadyHasReservation" => AlreadyBookedSentence,
            _ => ErrorSentences.ForCode(code),
        };
    }

    /// <summary>One trainer or centre in the filter.</summary>
    private sealed record TimeChoice(string Key, string Name);
}
