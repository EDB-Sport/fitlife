using System.ComponentModel.DataAnnotations;
using System.Globalization;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Booking;
using Microsoft.AspNetCore.Components;

namespace MemberPortal.Web.Components.Pages.Staff;

/// <summary>
/// The form on <c>/personale/mine-tider</c> that opens times for personal training (#1144): one day, from and to, one time per half
/// hour. Each time is one class session in Booking, with the same call as <c>/personale/hold</c>. A time where the Træner is busy is
/// skipped, so the form can be sent again after a failure without opening anything twice.
/// </summary>
/// <param name="bookingClient">Booking, through the gateway, with the cookie's token.</param>
public partial class OpenPersonalTraining(IBookingClient bookingClient)
{
    private const string OpenFormName = "aabn-tider";

    /// <summary>The account the times are opened for.</summary>
    [Parameter, EditorRequired]
    public string? InstructorAccountId { get; set; }

    /// <summary>The name to start the form with, or <see langword="null"/> when it isn't known.</summary>
    [Parameter, EditorRequired]
    public string? InstructorName { get; set; }

    /// <summary>At least one time was opened.</summary>
    [Parameter]
    public EventCallback OnOpened { get; set; }

    [SupplyParameterFromForm(FormName = OpenFormName, Name = nameof(Fields))]
    private OpenForm? Form { get; set; }

    private OpenForm Fields => Form ??= new OpenForm();

    private IReadOnlyList<Choice> Centers { get; set; } = [];

    private string? ConfirmationSentence { get; set; }

    private string? ErrorSentence { get; set; }

    /// <inheritdoc />
    protected override async Task OnInitializedAsync()
    {
        try
        {
            // No endpoint lists the centres, so they come from the class schedule, as on /personale/hold
            IReadOnlyList<ClassSessionResponse> sessions = await bookingClient.GetClassSessionsAsync(from: null, until: null, CancellationToken.None).ConfigureAwait(false);
            Centers = [.. sessions.DistinctBy(session => session.CenterId).Select(session => new Choice(session.CenterId, session.CenterName)).OrderBy(center => center.Name, StringComparer.OrdinalIgnoreCase)];
        }
        catch (BookingUnavailableException)
        {
            ErrorSentence = StaffTexts.CentersUnavailable;
        }
    }

    /// <inheritdoc />
    protected override void OnParametersSet()
    {
        if (string.IsNullOrEmpty(Fields.InstructorName))
        {
            Fields.InstructorName = InstructorName ?? string.Empty;
        }
    }

    // One call per half hour; stops at the first answer that says no to more than that one time
    private async Task OpenAsync()
    {
        int opened = 0;
        int skipped = 0;
        foreach (DateTimeOffset start in Fields.Starts())
        {
            string? code = await ScheduleAsync(start).ConfigureAwait(false);
            if (code is null)
            {
                opened++;
            }
            else if (string.Equals(code, "InstructorBusy", StringComparison.Ordinal))
            {
                skipped++;
            }
            else
            {
                ErrorSentence = StaffTexts.ForOpenCode(code);
                break;
            }
        }

        if (opened + skipped > 0)
        {
            ConfirmationSentence = StaffTexts.Opened(opened, skipped);
        }

        if (opened > 0)
        {
            // Booking's answer comes on another thread; the page may only be changed from the renderer's
            await InvokeAsync(OnOpened.InvokeAsync).ConfigureAwait(false);
        }
    }

    // Null when the time was opened, otherwise Booking's code, or Unavailable
    private async Task<string?> ScheduleAsync(DateTimeOffset start)
    {
        var request = new ScheduleClassSessionRequest(
            Fields.CenterId.GetValueOrDefault(),
            PersonalTraining.ClassTypeId,
            Fields.InstructorName.Trim(),
            start,
            PersonalTraining.DurationMinutes,
            PersonalTraining.Capacity,
            InstructorAccountId);
        try
        {
            ClientResult<int?> answer = await bookingClient.ScheduleClassSessionAsync(request, CancellationToken.None).ConfigureAwait(false);
            if (answer.IsOk)
            {
                return null;
            }

            return answer.Code;
        }
        catch (BookingUnavailableException)
        {
            return StaffTexts.UnavailableCode;
        }
    }

    /// <summary>One centre to choose in the form.</summary>
    private sealed record Choice(Guid Id, string Name);

    /// <summary>The fields of the form.</summary>
    internal sealed class OpenForm : IValidatableObject
    {
        [Required(ErrorMessage = "Vælg et center.")]
        public Guid? CenterId { get; set; }

        [Required(ErrorMessage = "Skriv dit navn.", AllowEmptyStrings = false)]
        public string InstructorName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Vælg en dag.")]
        public DateOnly? Day { get; set; }

        [Required(ErrorMessage = "Vælg et tidspunkt.")]
        public TimeOnly? From { get; set; }

        [Required(ErrorMessage = "Vælg et tidspunkt.")]
        public TimeOnly? Until { get; set; }

        /// <summary>When each time starts: every half hour from <see cref="From"/>, as long as a whole time fits before <see cref="Until"/>.</summary>
        /// <returns>The starts, in order.</returns>
        public IEnumerable<DateTimeOffset> Starts()
        {
            DateTimeOffset start = At(From);
            DateTimeOffset until = At(Until);
            for (; start.AddMinutes(PersonalTraining.DurationMinutes) <= until; start = start.AddMinutes(PersonalTraining.DurationMinutes))
            {
                yield return start;
            }
        }

        /// <inheritdoc />
        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (!Starts().Any())
            {
                yield return new ValidationResult(StaffTexts.AtLeastHalfAnHour, [nameof(Until)]);
            }
        }

        private DateTimeOffset At(TimeOnly? time)
        {
            return StaffTime.ToBooking(Day.GetValueOrDefault().ToDateTime(time.GetValueOrDefault()));
        }
    }
}
