using System.ComponentModel.DataAnnotations;
using System.Globalization;
using FitLife.Authentication;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Components.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;

namespace MemberPortal.Web.Components.Pages.Staff;

/// <summary>
/// The staff page <c>/personale/hold</c> (#739): a Træner or Admin schedules a class session (#238), moves its start (#241), changes
/// its capacity (#1029) and cancels it (#239). Static, with one form per button and the antiforgery token (ADR 003). Booking checks the role again on
/// each call (ADR 009); the page shows its answer, and the buttons only where the person may change the class session (#1143). The centres and class types to choose from come from the class schedule:
/// no endpoint lists them. The schedule is shown a period at a time, 62 days, the longest window Booking answers, so staff reach
/// the class sessions scheduled up to a year ahead (#1205, #1206).
/// </summary>
/// <param name="bookingClient">Booking, through the gateway, with the cookie's token.</param>
/// <param name="clock">Tells the time now: today, the first day of the period the page shows (#1205), and the latest start the inputs allow (#1206).</param>
[Authorize(Policy = FitLifePolicies.TraenerOrAdmin)]
public partial class StaffClassSessions(IBookingClient bookingClient, TimeProvider clock)
{
    private const string ScheduleFormName = "planlaeg-hold";

    // The staff page shows what is scheduled further ahead than a member can reserve: the longest window Booking answers (#1205)
    private const int DaysInThePeriod = 62;

    // The same limits as Booking's domain (#1206). The portal doesn't reference the service, so the page keeps them for its inputs;
    // Booking refuses a value over them anyway
    private const int MaxCapacity = 200;
    private const int MaxDurationMinutes = 240;
    private const int MaxInstructorNameLength = 100;
    private static readonly TimeSpan HowFarAheadAClassSessionCanStart = TimeSpan.FromDays(365);

    // Set from the posted schedule form, whose inputs are named after Fields (#892); null otherwise, and then Fields makes an empty one
    [SupplyParameterFromForm(FormName = ScheduleFormName, Name = nameof(Fields))]
    private ScheduleForm? Form { get; set; }

    // The new start from a posted "Flyt" form; every row's input has this name
    [SupplyParameterFromForm]
    private DateTime? NewStart { get; set; }

    // The new capacity from a posted "Ret pladser" form (#1029); every row's input has this name
    [SupplyParameterFromForm]
    private int? NewCapacity { get; set; }

    // The class session whose list of who is on it is open (#1024). A link, not a script: the page is static
    [SupplyParameterFromQuery(Name = "vis")]
    private Guid? ShownClassSessionId { get; set; }

    // The period's first day as yyyy-MM-dd; a value that isn't a day, or is before today, starts the period at today (#1205)
    [SupplyParameterFromQuery(Name = "from")]
    private string? FromQuery { get; set; }

    // Null in a test without a log-in; the page's policy stops everyone else without one
    [CascadingParameter]
    private Task<AuthenticationState>? AuthenticationState { get; set; }

    private StaffAccount Staff { get; set; } = new(AccountId: null, IsAdmin: false);

    private ScheduleForm Fields => Form ??= new ScheduleForm();

    private IReadOnlyList<ClassSessionResponse> ClassSessions { get; set; } = [];

    private IReadOnlyList<Choice> Centers { get; set; } = [];

    private IReadOnlyList<Choice> ClassTypes { get; set; } = [];

    private string? ConfirmationSentence { get; set; }

    private string? ErrorSentence { get; set; }

    /// <summary>The period's first day: today, or the day <c>from</c> names when it is later.</summary>
    private DateOnly PeriodFrom { get; set; }

    /// <summary>The period's last day: 61 days after <see cref="PeriodFrom"/>, or the last day a class session may start on.</summary>
    private DateOnly PeriodTo { get; set; }

    /// <summary>Today, which the period starts at, and which it can't move back past.</summary>
    private DateOnly Today { get; set; }

    /// <summary>The last day a class session may start on: a year from today (#1206).</summary>
    private DateOnly LastDay => Today.AddDays((int)HowFarAheadAClassSessionCanStart.TotalDays);

    /// <summary>The period as a link or a form sends it: <c>yyyy-MM-dd</c>.</summary>
    private string PeriodFromValue => PeriodFrom.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>The period's days as the page shows them, <c>dd-MM-yyyy</c>.</summary>
    private string PeriodLabel => string.Create(CultureInfo.InvariantCulture, $"{PeriodFrom:dd-MM-yyyy} – {PeriodTo:dd-MM-yyyy}");

    /// <summary>Whether the period has moved past today, so there is a period to go back to.</summary>
    private bool HasPreviousPeriod => PeriodFrom > Today;

    /// <summary>Whether a class session may start after the period, so there is a period to go on to.</summary>
    private bool HasNextPeriod => PeriodTo < LastDay;

    // The latest start the "Starttid" and "Flyt" inputs allow: a year from now (#1206)
    private string MaxStart => StaffTime.ForInput(clock.GetUtcNow().Add(HowFarAheadAClassSessionCanStart));

    /// <inheritdoc />
    protected override async Task OnInitializedAsync()
    {
        Today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        PeriodFrom = Today;
        if (DateOnly.TryParse(FromQuery, CultureInfo.InvariantCulture, out DateOnly askedFrom) && askedFrom > Today)
        {
            PeriodFrom = askedFrom;
            if (PeriodFrom > LastDay)
            {
                PeriodFrom = LastDay;
            }
        }

        PeriodTo = PeriodFrom.AddDays(DaysInThePeriod - 1);
        if (PeriodTo > LastDay)
        {
            PeriodTo = LastDay;
        }

        if (AuthenticationState is not null)
        {
            Staff = StaffAccount.Of((await AuthenticationState.ConfigureAwait(false)).User);
        }

        await LoadAsync().ConfigureAwait(false);
    }

    // Nobody can change a cancelled class session
    private bool MayChange(ClassSessionResponse session)
    {
        return !session.IsCancelled && Staff.MayChange(session);
    }

    // The class type and start a row's buttons and input labels name, so two rows don't both read "Flyt" (#1123)
    private static string RowText(ClassSessionResponse session)
    {
        return ClassSessionRowText.For(session.ClassTypeName, session.StartTime);
    }

    private static string Seats(ClassSessionResponse session)
    {
        if (session.IsCancelled)
        {
            return StaffTexts.CancelledText;
        }

        return $"{session.FreeSeats.ToString(CultureInfo.InvariantCulture)} af {session.Capacity.ToString(CultureInfo.InvariantCulture)}";
    }

    // Opens the class session's list, or closes it when it is open; both stay at its row, in the period the page shows
    private string ParticipantsLink(Guid classSessionId)
    {
        List<string> query = [];
        if (HasPreviousPeriod)
        {
            query.Add($"from={PeriodFromValue}");
        }

        if (classSessionId != ShownClassSessionId)
        {
            query.Add($"vis={classSessionId}");
        }

        if (query.Count == 0)
        {
            return $"/personale/hold#hold-{classSessionId}";
        }

        return $"/personale/hold?{string.Join("&", query)}#hold-{classSessionId}";
    }

    // The next period: a link, not a button, because the page is static (ADR 003)
    private string NextPeriodLink()
    {
        return PeriodLink(PeriodFrom.AddDays(DaysInThePeriod));
    }

    // The previous period, but not before today: nothing before it is scheduled
    private string PreviousPeriodLink()
    {
        DateOnly earlier = PeriodFrom.AddDays(-DaysInThePeriod);
        if (earlier < Today)
        {
            earlier = Today;
        }

        return PeriodLink(earlier);
    }

    // The page's address for a period that starts on a day
    private static string PeriodLink(DateOnly from)
    {
        return $"/personale/hold?from={from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";
    }

    private string ParticipantsLinkText(Guid classSessionId)
    {
        if (classSessionId == ShownClassSessionId)
        {
            return StaffTexts.HideParticipants;
        }

        return StaffTexts.ShowParticipants;
    }

    private async Task LoadAsync()
    {
        try
        {
            ClassSessions = await bookingClient.GetClassSessionsAsync(PeriodFrom, PeriodTo, CancellationToken.None).ConfigureAwait(false);
        }
        catch (BookingUnavailableException)
        {
            ErrorSentence = StaffTexts.Unavailable;
            return;
        }

        Centers = [.. ClassSessions.DistinctBy(session => session.CenterId).Select(session => new Choice(session.CenterId, session.CenterName))];
        ClassTypes = [.. ClassSessions.DistinctBy(session => session.ClassTypeId).Select(session => new Choice(session.ClassTypeId, session.ClassTypeName))];
    }

    private async Task ScheduleAsync()
    {
        ScheduleForm fields = Fields;
        var request = new ScheduleClassSessionRequest(
            fields.CenterId.GetValueOrDefault(),
            fields.ClassTypeId.GetValueOrDefault(),
            fields.InstructorName.Trim(),
            StaffTime.ToBooking(fields.StartsAt.GetValueOrDefault()),
            fields.DurationMinutes,
            fields.Capacity,
            fields.InstructorAccountId?.ToString());
        bool scheduled = await ChangeAsync(token => bookingClient.ScheduleClassSessionAsync(request, token), StaffTexts.Scheduled, StaffTexts.ForScheduleCode).ConfigureAwait(false);
        if (scheduled)
        {
            Form = new ScheduleForm();
        }
    }

    private async Task MoveAsync(Guid classSessionId)
    {
        if (NewStart is not DateTime newStart)
        {
            ErrorSentence = StaffTexts.StartNotInTheFuture;
            return;
        }

        await ChangeAsync(token => bookingClient.ChangeStartAsync(classSessionId, StaffTime.ToBooking(newStart), token), StaffTexts.Moved, StaffTexts.ForCode).ConfigureAwait(false);
    }

    private async Task ChangeCapacityAsync(Guid classSessionId)
    {
        if (NewCapacity is not int newCapacity)
        {
            ErrorSentence = StaffTexts.CapacityUnderOne;
            return;
        }

        await ChangeAsync(token => bookingClient.ChangeCapacityAsync(classSessionId, newCapacity, token), StaffTexts.CapacityChanged, StaffTexts.ForCode).ConfigureAwait(false);
    }

    private async Task CancelAsync(Guid classSessionId)
    {
        await ChangeAsync(token => bookingClient.CancelClassSessionAsync(classSessionId, token), StaffTexts.Cancelled, StaffTexts.ForCode).ConfigureAwait(false);
    }

    // One staff change: its confirmation and the schedule read again, or the rejection's sentence, or the generic one
    private async Task<bool> ChangeAsync(Func<CancellationToken, Task<ClientResult<int?>>> change, string confirmation, Func<string?, string> rejection)
    {
        ClientResult<int?> answer;
        try
        {
            answer = await change(CancellationToken.None).ConfigureAwait(false);
        }
        catch (BookingUnavailableException)
        {
            ErrorSentence = ErrorSentences.Generic;
            return false;
        }

        if (!answer.IsOk)
        {
            ErrorSentence = rejection(answer.Code);
            return false;
        }

        ConfirmationSentence = confirmation;
        await LoadAsync().ConfigureAwait(false);
        return true;
    }

    /// <summary>One centre or class type to choose in the form.</summary>
    private sealed record Choice(Guid Id, string Name);

    /// <summary>The fields of the schedule form: those of <see cref="ScheduleClassSessionRequest"/>.</summary>
    internal sealed class ScheduleForm
    {
        [Required(ErrorMessage = "Vælg et center.")]
        public Guid? CenterId { get; set; }

        [Required(ErrorMessage = "Vælg en holdtype.")]
        public Guid? ClassTypeId { get; set; }

        [Required(ErrorMessage = "Skriv instruktørens navn.", AllowEmptyStrings = false)]
        [StringLength(MaxInstructorNameLength, ErrorMessage = "Instruktørens navn kan højst være 100 tegn.")]
        public string InstructorName { get; set; } = string.Empty;

        public Guid? InstructorAccountId { get; set; }

        [Required(ErrorMessage = "Vælg en starttid.")]
        public DateTime? StartsAt { get; set; }

        [Range(1, MaxDurationMinutes, ErrorMessage = "Varigheden skal være mellem 1 og 240 minutter.")]
        public int DurationMinutes { get; set; } = 60;

        [Range(1, MaxCapacity, ErrorMessage = "Pladser skal være mellem 1 og 200.")]
        public int Capacity { get; set; } = 20;
    }
}
