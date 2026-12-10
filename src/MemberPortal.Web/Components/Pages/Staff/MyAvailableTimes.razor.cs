using System.ComponentModel.DataAnnotations;
using FitLife.Authentication;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Clients.Training;
using MemberPortal.Web.Components.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;

namespace MemberPortal.Web.Components.Pages.Staff;

/// <summary>
/// The staff page <c>/personale/kalender</c> (#1110): the Træner's own ledige tider in Training, grouped by day, with a form that
/// puts a new one into the calendar and a button that removes one no member has picked. The centres to choose from come from
/// Booking's class schedule, as on <see cref="OpenPersonalTraining"/>: no endpoint lists them.
/// </summary>
/// <param name="trainingClient">Training, through the gateway, with the cookie's token.</param>
/// <param name="bookingClient">Booking, through the gateway, for the centres.</param>
[Authorize(Policy = FitLifePolicies.TraenerOrAdmin)]
public partial class MyAvailableTimes(ITrainingClient trainingClient, IBookingClient bookingClient)
{
    /// <summary>The name of the form that removes a ledig tid.</summary>
    public const string RemoveFormName = "fjern-ledig-tid";

    private const string AddFormName = "laeg-ledig-tid";

    private const int DefaultMinutes = 30;

    // The ledig tid whose "Fjern" was pressed: the button's value
    [SupplyParameterFromForm(FormName = RemoveFormName)]
    private Guid? RemoveId { get; set; }

    [SupplyParameterFromForm(FormName = AddFormName, Name = nameof(Fields))]
    private AddForm? Form { get; set; }

    private AddForm Fields => Form ??= new AddForm();

    // Null until Training has answered, and when it can't be read
    private IReadOnlyList<AvailableTimeResponse>? Mine { get; set; }

    private IEnumerable<IGrouping<DateTime, AvailableTimeResponse>> Days => (Mine ?? []).GroupBy(time => DanishTime.Of(time.StartTime).Date);

    private IReadOnlyList<Choice> Centers { get; set; } = [];

    private string? ConfirmationSentence { get; set; }

    private string? ErrorSentence { get; set; }

    /// <inheritdoc />
    protected override async Task OnInitializedAsync()
    {
        try
        {
            IReadOnlyList<ClassSessionResponse> sessions = await bookingClient.GetClassSessionsAsync(from: null, until: null, CancellationToken.None).ConfigureAwait(false);
            Centers = [.. sessions.DistinctBy(session => session.CenterId).Select(session => new Choice(session.CenterId, session.CenterName)).OrderBy(center => center.Name, StringComparer.OrdinalIgnoreCase)];
        }
        catch (BookingUnavailableException)
        {
            ErrorSentence = StaffTexts.CentersUnavailable;
        }

        await LoadAsync().ConfigureAwait(false);
    }

    private async Task LoadAsync()
    {
        try
        {
            Mine = await trainingClient.GetMyAvailableTimesAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (TrainingUnavailableException)
        {
            ErrorSentence = StaffTexts.CalendarUnavailable;
        }
    }

    private string CenterName(Guid centerId)
    {
        return Centers.FirstOrDefault(center => center.Id == centerId)?.Name ?? string.Empty;
    }

    private static string RowText(AvailableTimeResponse time)
    {
        return $"{StaffTexts.AvailableTimeRow} {DanishDateTimeFormat.Format(DanishTime.Of(time.StartTime))}";
    }

    private async Task AddAsync()
    {
        var request = new AddAvailableTimeRequest(
            StaffTime.ToBooking(Fields.Day.GetValueOrDefault().ToDateTime(Fields.From.GetValueOrDefault())),
            Fields.Minutes,
            Fields.CenterId.GetValueOrDefault());
        if (await SendAsync(() => trainingClient.AddAvailableTimeAsync(request, CancellationToken.None)).ConfigureAwait(false))
        {
            ConfirmationSentence = StaffTexts.AvailableTimeAdded;
            await LoadAsync().ConfigureAwait(false);
        }
    }

    private async Task RemoveAsync()
    {
        if (RemoveId is not Guid id)
        {
            ErrorSentence = ErrorSentences.Generic;
            return;
        }

        if (await SendAsync(() => trainingClient.RemoveAvailableTimeAsync(id, CancellationToken.None)).ConfigureAwait(false))
        {
            ConfirmationSentence = StaffTexts.TimeRemoved;
            await LoadAsync().ConfigureAwait(false);
        }
    }

    // True when Training did what was asked; otherwise the error sentence is set
    private async Task<bool> SendAsync(Func<Task<ClientResult<int?>>> call)
    {
        try
        {
            ClientResult<int?> answer = await call().ConfigureAwait(false);
            if (!answer.IsOk)
            {
                ErrorSentence = StaffTexts.ForCalendarCode(answer.Code);
            }

            return answer.IsOk;
        }
        catch (TrainingUnavailableException)
        {
            ErrorSentence = ErrorSentences.Generic;
            return false;
        }
    }

    /// <summary>One centre to choose in the form.</summary>
    private sealed record Choice(Guid Id, string Name);

    /// <summary>The fields of the form.</summary>
    internal sealed class AddForm
    {
        [Required(ErrorMessage = "Vælg et center.")]
        public Guid? CenterId { get; set; }

        [Required(ErrorMessage = "Vælg en dag.")]
        public DateOnly? Day { get; set; }

        [Required(ErrorMessage = "Vælg et tidspunkt.")]
        public TimeOnly? From { get; set; }

        [Range(1, 240, ErrorMessage = StaffTexts.AvailableTimeLength)]
        public int Minutes { get; set; } = DefaultMinutes;
    }
}
