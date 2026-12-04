using FitLife.Authentication;
using FitLife.OpenApi;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using TrainingService.Domain;

namespace TrainingService.Api;

/// <summary>A Træner's ledige tider (#1110): the calendar of the account in the token, and only that one.</summary>
[ApiController]
[Route("available-times")]
[Authorize(Roles = FitLifeRoles.Traener + "," + FitLifeRoles.Admin)]
public sealed class AvailableTimesController : ControllerBase
{
    private readonly ITrainerCalendarRepository _calendars;
    private readonly TimeProvider _clock;

    /// <summary>Creates the controller.</summary>
    /// <param name="calendars">Where the calendars are stored.</param>
    /// <param name="clock">Tells the time now.</param>
    public AvailableTimesController(ITrainerCalendarRepository calendars, TimeProvider clock)
    {
        _calendars = calendars;
        _clock = clock;
    }

    /// <summary>Lists the upcoming ledige tider of the token's account, by start. A time that has ended is left out.</summary>
    /// <remarks>Empty for an account that has added none.</remarks>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <response code="403">The token has neither the role Træner nor Admin.</response>
    [HttpGet("mine")]
    [ProducesResponseType<IReadOnlyList<AvailableTimeResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<AvailableTimeResponse>>> GetMine(CancellationToken cancellationToken)
    {
        TrainerCalendar? calendar = await _calendars.FindAsync(User.GetAccountId(), cancellationToken).ConfigureAwait(false);
        DateTimeOffset now = _clock.GetUtcNow();
        return Ok((calendar?.Times ?? []).Where(time => time.End > now).Select(AvailableTimeResponse.Of).ToList());
    }

    /// <summary>Adds a ledig tid to the calendar of the token's account.</summary>
    /// <remarks>The start is after now, the length is 1 to 240 minutes, and the time doesn't overlap another of the Træner's, at any centre.</remarks>
    /// <param name="request">The start, the length and the centre.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <response code="400">The start is not in the future (code StartNotInTheFuture), or the length is under a minute (code DurationUnderOneMinute) or over 240 minutes (code DurationOverLimit).</response>
    /// <response code="403">The token has neither the role Træner nor Admin.</response>
    /// <response code="409">The time overlaps another (code OverlapsAnotherTime), or another request changed the calendar at the same time (code ConcurrentChange).</response>
    [HttpPost]
    [ProblemCodes(
        StatusCodes.Status400BadRequest,
        nameof(AddTimeResult.StartNotInTheFuture),
        nameof(AddTimeResult.DurationUnderOneMinute),
        nameof(AddTimeResult.DurationOverLimit))]
    [ProblemCodes(StatusCodes.Status409Conflict, nameof(AddTimeResult.OverlapsAnotherTime), TrainingProblems.ConcurrentChange)]
    [ProducesResponseType<AvailableTimeResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<ActionResult<AvailableTimeResponse>> Post(AddAvailableTimeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        string personalTrainer = User.GetAccountId();
        TrainerCalendar calendar = await _calendars.FindAsync(personalTrainer, cancellationToken).ConfigureAwait(false) ?? new TrainerCalendar(personalTrainer);

        var id = Guid.NewGuid();
        AddTimeResult result = calendar.Add(id, request.StartTime, DurationOf(request.DurationMinutes), request.CenterId, _clock.GetUtcNow());
        if (result != AddTimeResult.Added)
        {
            return AddProblem(result);
        }

        await _calendars.SaveAsync(calendar, cancellationToken).ConfigureAwait(false);
        AvailableTime added = calendar.Times.Single(time => time.Id == id);
        return StatusCode(StatusCodes.Status201Created, AvailableTimeResponse.Of(added));
    }

    /// <summary>Removes a ledig tid from the calendar of the token's account, if no member has picked it.</summary>
    /// <param name="id">The time's id.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <response code="403">The token has neither the role Træner nor Admin.</response>
    /// <response code="404">The account's calendar has no such time (code TimeNotFound).</response>
    /// <response code="409">A member has picked the time (code TimePicked), or another request changed the calendar at the same time (code ConcurrentChange).</response>
    [HttpDelete("{id:guid}")]
    [ProblemCodes(StatusCodes.Status404NotFound, nameof(RemoveTimeResult.NotFound))]
    [ProblemCodes(StatusCodes.Status409Conflict, nameof(RemoveTimeResult.TimePicked), TrainingProblems.ConcurrentChange)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<Results<NoContent, ProblemHttpResult>> Delete(Guid id, CancellationToken cancellationToken)
    {
        TrainerCalendar? calendar = await _calendars.FindAsync(User.GetAccountId(), cancellationToken).ConfigureAwait(false);
        if (calendar is null)
        {
            return TimeNotFound();
        }

        RemoveTimeResult result = calendar.Remove(id);
        switch (result)
        {
            case RemoveTimeResult.Removed:
                await _calendars.SaveAsync(calendar, cancellationToken).ConfigureAwait(false);
                return TypedResults.NoContent();
            case RemoveTimeResult.TimePicked:
                return TrainingProblems.Typed(StatusCodes.Status409Conflict, "A member has picked the time, so it can't be removed.", nameof(RemoveTimeResult.TimePicked));
            default:
                return TimeNotFound();
        }
    }

    // A length too big for a TimeSpan is over the limit all the same
    private static TimeSpan DurationOf(int minutes)
    {
        if (minutes > TrainerCalendar.MaxDuration.TotalMinutes)
        {
            return TrainerCalendar.MaxDuration + TimeSpan.FromMinutes(1);
        }

        return TimeSpan.FromMinutes(minutes);
    }

    private static ProblemHttpResult TimeNotFound()
    {
        return TrainingProblems.Typed(StatusCodes.Status404NotFound, "The calendar has no such time.", "TimeNotFound");
    }

    private ObjectResult AddProblem(AddTimeResult result)
    {
        return result switch
        {
            AddTimeResult.StartNotInTheFuture =>
                TrainingProblems.Create(this, StatusCodes.Status400BadRequest, "The start time must be after now.", nameof(AddTimeResult.StartNotInTheFuture)),
            AddTimeResult.DurationUnderOneMinute =>
                TrainingProblems.Create(this, StatusCodes.Status400BadRequest, "The time must last at least a minute.", nameof(AddTimeResult.DurationUnderOneMinute)),
            AddTimeResult.DurationOverLimit =>
                TrainingProblems.Create(this, StatusCodes.Status400BadRequest, "The time must last at most 240 minutes.", nameof(AddTimeResult.DurationOverLimit)),
            _ =>
                TrainingProblems.Create(this, StatusCodes.Status409Conflict, "The time overlaps another of the Træner's times.", nameof(AddTimeResult.OverlapsAnotherTime)),
        };
    }
}
