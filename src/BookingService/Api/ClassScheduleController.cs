using System.Diagnostics;
using BookingService.Application;
using FitLife.Authentication;
using FitLife.OpenApi;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace BookingService.Api;

/// <summary>
/// The class schedule over HTTP: reading it (#254, <see cref="GetClassSessionsQueryHandler"/>), scheduling a class session on it
/// (#238, <see cref="ScheduleClassSessionCommandHandler"/>), cancelling one (#239), moving one to a new start (#241)
/// and who is on one (#1024).
/// </summary>
[ApiController]
[Route("class-sessions")]
public sealed class ClassScheduleController : ControllerBase
{
    private readonly GetClassSessionsQueryHandler _classSchedule;

    /// <summary>Creates the controller.</summary>
    /// <param name="classSchedule">Answers the class schedule.</param>
    public ClassScheduleController(GetClassSessionsQueryHandler classSchedule)
    {
        _classSchedule = classSchedule;
    }

    /// <summary>Lists the upcoming class sessions of a centre and a class type, or of all of them, by start, with names and free seats. No login needed.</summary>
    /// <remarks>Only class sessions that start after now. A cancelled one has no free seats. An unknown centre or class type has an empty name.</remarks>
    /// <param name="centerId">The centre; leave it out for every centre.</param>
    /// <param name="classTypeId">The class type; leave it out for every class type. An unknown one gives an empty list (#1030).</param>
    /// <param name="cancellationToken">Stops the request.</param>
    [HttpGet]
    [AllowAnonymous]
    [ProducesResponseType<IReadOnlyList<ClassSessionResponse>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ClassSessionResponse>>> GetClassSessions([FromQuery] Guid? centerId, [FromQuery] Guid? classTypeId, CancellationToken cancellationToken)
    {
        IReadOnlyList<ClassSessionSummary> schedule = await _classSchedule.Handle(new GetClassSessionsQuery(centerId, classTypeId), cancellationToken).ConfigureAwait(false);
        return Ok(schedule.Select(ToResponse).ToList());
    }

    /// <summary>Schedules a class session (#238). It then shows in the class schedule, and members can reserve a seat on it.</summary>
    /// <param name="request">Where, what, with whom, when, how long and how many seats.</param>
    /// <param name="scheduleClassSession">Checks the request and saves the class session.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <response code="400">The start is not after now (code StartNotInTheFuture), the capacity or the duration is under 1 (code CapacityUnderOne or DurationUnderOneMinute), or the instructor's name is missing (code InstructorNameMissing).</response>
    /// <response code="403">The token has neither the role Træner nor Admin.</response>
    /// <response code="404">No such center (code CenterNotFound) or class type (code ClassTypeNotFound).</response>
    [HttpPost]
    [Authorize(Roles = FitLifeRoles.Traener + "," + FitLifeRoles.Admin)]
    [Consumes("application/json")]
    [ProblemCodes(
        StatusCodes.Status400BadRequest,
        nameof(ScheduleClassSessionOutcome.StartNotInTheFuture),
        nameof(ScheduleClassSessionOutcome.CapacityUnderOne),
        nameof(ScheduleClassSessionOutcome.DurationUnderOneMinute),
        nameof(ScheduleClassSessionOutcome.InstructorNameMissing))]
    [ProblemCodes(StatusCodes.Status404NotFound, nameof(ScheduleClassSessionOutcome.CenterNotFound), nameof(ScheduleClassSessionOutcome.ClassTypeNotFound))]
    [ProducesResponseType<ClassSessionResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<ClassSessionResponse>> PostClassSession(
        ScheduleClassSessionRequest request,
        [FromServices] ScheduleClassSessionCommandHandler scheduleClassSession,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(scheduleClassSession);
        var command = new ScheduleClassSessionCommand(
            request.CenterId,
            request.ClassTypeId,
            request.InstructorName,
            request.StartsAt,
            request.DurationMinutes,
            request.Capacity);
        ScheduleClassSessionResult result = await scheduleClassSession.Handle(command, cancellationToken).ConfigureAwait(false);
        switch (result.Outcome)
        {
            case ScheduleClassSessionOutcome.Scheduled when result.ClassSession is { } classSession:
                return StatusCode(StatusCodes.Status201Created, ToResponse(classSession));
            case ScheduleClassSessionOutcome.StartNotInTheFuture:
                return ReservationProblems.Create(this, StatusCodes.Status400BadRequest, "The start time must be after now.", nameof(ScheduleClassSessionOutcome.StartNotInTheFuture));
            case ScheduleClassSessionOutcome.CapacityUnderOne:
                return ReservationProblems.Create(this, StatusCodes.Status400BadRequest, "The capacity must be at least 1.", nameof(ScheduleClassSessionOutcome.CapacityUnderOne));
            case ScheduleClassSessionOutcome.DurationUnderOneMinute:
                return ReservationProblems.Create(this, StatusCodes.Status400BadRequest, "The duration must be at least 1 minute.", nameof(ScheduleClassSessionOutcome.DurationUnderOneMinute));
            case ScheduleClassSessionOutcome.InstructorNameMissing:
                return ReservationProblems.Create(this, StatusCodes.Status400BadRequest, "The instructor's name is missing.", nameof(ScheduleClassSessionOutcome.InstructorNameMissing));
            case ScheduleClassSessionOutcome.CenterNotFound:
                return ReservationProblems.Create(this, StatusCodes.Status404NotFound, "No such center.", nameof(ScheduleClassSessionOutcome.CenterNotFound));
            case ScheduleClassSessionOutcome.ClassTypeNotFound:
                return ReservationProblems.Create(this, StatusCodes.Status404NotFound, "No such class type.", nameof(ScheduleClassSessionOutcome.ClassTypeNotFound));
            default:
                throw new UnreachableException($"ScheduleClassSessionOutcome.{result.Outcome} has no status code.");
        }
    }

    /// <summary>
    /// Cancels a class session (#239): its reservations and waitlist entries are removed, the class schedule shows it as cancelled
    /// and nobody can reserve a seat on it. The members who had a reservation or a waitlist entry are told through ClassSessionCancelled (#242).
    /// </summary>
    /// <param name="id">The class session.</param>
    /// <param name="cancelClassSession">Cancels and saves the class session.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <response code="403">The token has neither the role Træner nor Admin.</response>
    /// <response code="404">No such class session (code ClassSessionNotFound).</response>
    /// <response code="409">The class session is already cancelled (code ClassSessionAlreadyCancelled), has started (code ClassSessionStarted), or another request changed it at the same time (code ConcurrentChange).</response>
    [HttpPost("{id:guid}/cancellation")]
    [ProblemCodes(StatusCodes.Status404NotFound, nameof(CancelClassSessionOutcome.ClassSessionNotFound))]
    [ProblemCodes(
        StatusCodes.Status409Conflict,
        nameof(CancelClassSessionOutcome.ClassSessionAlreadyCancelled),
        nameof(CancelClassSessionOutcome.ClassSessionStarted),
        nameof(ReserveSeatOutcome.ConcurrentChange))]
    [Authorize(Roles = FitLifeRoles.Traener + "," + FitLifeRoles.Admin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<Results<NoContent, ProblemHttpResult>> PostCancellation(Guid id, [FromServices] CancelClassSessionCommandHandler cancelClassSession, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cancelClassSession);
        CancelClassSessionOutcome outcome = await cancelClassSession.Handle(new CancelClassSessionCommand(id), cancellationToken).ConfigureAwait(false);
        switch (outcome)
        {
            case CancelClassSessionOutcome.Cancelled:
                return TypedResults.NoContent();
            case CancelClassSessionOutcome.ClassSessionNotFound:
                return CancellationProblem(StatusCodes.Status404NotFound, "No such class session.", outcome);
            case CancelClassSessionOutcome.ClassSessionAlreadyCancelled:
                return CancellationProblem(StatusCodes.Status409Conflict, "The class session is already cancelled.", outcome);
            case CancelClassSessionOutcome.ClassSessionStarted:
                return CancellationProblem(StatusCodes.Status409Conflict, "The class session has started.", outcome);
            default:
                throw new UnreachableException($"CancelClassSessionOutcome.{outcome} has no status code.");
        }
    }

    /// <summary>
    /// Moves a class session to a new start time (#241). Its reservations and waitlist entries are kept, and the members who had a
    /// reservation can cancel free; they are told through ClassSessionChanged (#242).
    /// </summary>
    /// <param name="id">The class session.</param>
    /// <param name="request">The new start time.</param>
    /// <param name="changeStart">Moves and saves the class session.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <response code="403">The token has neither the role Træner nor Admin.</response>
    /// <response code="404">No such class session (code ClassSessionNotFound).</response>
    /// <response code="409">The class session is cancelled (code ClassSessionCancelled), has started (code ClassSessionStarted), the new start is not after now (code StartNotInTheFuture), or another request changed it at the same time (code ConcurrentChange).</response>
    [HttpPut("{id:guid}/start")]
    [ProblemCodes(StatusCodes.Status404NotFound, nameof(ChangeClassSessionStartOutcome.ClassSessionNotFound))]
    [ProblemCodes(
        StatusCodes.Status409Conflict,
        nameof(ChangeClassSessionStartOutcome.ClassSessionCancelled),
        nameof(ChangeClassSessionStartOutcome.ClassSessionStarted),
        nameof(ChangeClassSessionStartOutcome.StartNotInTheFuture),
        nameof(ReserveSeatOutcome.ConcurrentChange))]
    [Authorize(Roles = FitLifeRoles.Traener + "," + FitLifeRoles.Admin)]
    [Consumes("application/json")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<Results<NoContent, ProblemHttpResult>> PutStart(
        Guid id,
        ChangeStartRequest request,
        [FromServices] ChangeClassSessionStartCommandHandler changeStart,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(changeStart);
        ChangeClassSessionStartOutcome outcome = await changeStart.Handle(new ChangeClassSessionStartCommand(id, request.StartsAt), cancellationToken).ConfigureAwait(false);
        switch (outcome)
        {
            case ChangeClassSessionStartOutcome.Changed:
                return TypedResults.NoContent();
            case ChangeClassSessionStartOutcome.ClassSessionNotFound:
                return CodedProblem(StatusCodes.Status404NotFound, "No such class session.", outcome.ToString());
            case ChangeClassSessionStartOutcome.ClassSessionCancelled:
                return CodedProblem(StatusCodes.Status409Conflict, "The class session is cancelled.", outcome.ToString());
            case ChangeClassSessionStartOutcome.ClassSessionStarted:
                return CodedProblem(StatusCodes.Status409Conflict, "The class session has started.", outcome.ToString());
            case ChangeClassSessionStartOutcome.StartNotInTheFuture:
                return CodedProblem(StatusCodes.Status409Conflict, "The new start time must be after now.", outcome.ToString());
            default:
                throw new UnreachableException($"ChangeClassSessionStartOutcome.{outcome} has no status code.");
        }
    }

    /// <summary>
    /// Changes how many members can have a reservation on a class session (#1029). New seats go to the first waitlist entries, in
    /// order, each with ReservationMade; a lower capacity keeps every reservation.
    /// </summary>
    /// <param name="id">The class session.</param>
    /// <param name="request">The new capacity.</param>
    /// <param name="changeCapacity">Changes and saves the class session.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <response code="403">The token has neither the role Træner nor Admin.</response>
    /// <response code="404">No such class session (code ClassSessionNotFound).</response>
    /// <response code="409">The class session is cancelled (code ClassSessionCancelled), has started (code ClassSessionStarted), the new capacity is under 1 (code CapacityUnderOne) or under the reservations (code CapacityUnderReservations), or another request changed it at the same time (code ConcurrentChange).</response>
    [HttpPut("{id:guid}/capacity")]
    [ProblemCodes(StatusCodes.Status404NotFound, nameof(ChangeClassSessionCapacityOutcome.ClassSessionNotFound))]
    [ProblemCodes(
        StatusCodes.Status409Conflict,
        nameof(ChangeClassSessionCapacityOutcome.ClassSessionCancelled),
        nameof(ChangeClassSessionCapacityOutcome.ClassSessionStarted),
        nameof(ChangeClassSessionCapacityOutcome.CapacityUnderOne),
        nameof(ChangeClassSessionCapacityOutcome.CapacityUnderReservations),
        nameof(ReserveSeatOutcome.ConcurrentChange))]
    [Authorize(Roles = FitLifeRoles.Traener + "," + FitLifeRoles.Admin)]
    [Consumes("application/json")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<Results<NoContent, ProblemHttpResult>> PutCapacity(
        Guid id,
        ChangeCapacityRequest request,
        [FromServices] ChangeClassSessionCapacityCommandHandler changeCapacity,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(changeCapacity);
        ChangeClassSessionCapacityOutcome outcome = await changeCapacity.Handle(new ChangeClassSessionCapacityCommand(id, request.Capacity), cancellationToken).ConfigureAwait(false);
        switch (outcome)
        {
            case ChangeClassSessionCapacityOutcome.Changed:
                return TypedResults.NoContent();
            case ChangeClassSessionCapacityOutcome.ClassSessionNotFound:
                return CodedProblem(StatusCodes.Status404NotFound, "No such class session.", outcome.ToString());
            case ChangeClassSessionCapacityOutcome.ClassSessionCancelled:
                return CodedProblem(StatusCodes.Status409Conflict, "The class session is cancelled.", outcome.ToString());
            case ChangeClassSessionCapacityOutcome.ClassSessionStarted:
                return CodedProblem(StatusCodes.Status409Conflict, "The class session has started.", outcome.ToString());
            case ChangeClassSessionCapacityOutcome.CapacityUnderOne:
                return CodedProblem(StatusCodes.Status409Conflict, "The capacity must be at least 1.", outcome.ToString());
            case ChangeClassSessionCapacityOutcome.CapacityUnderReservations:
                return CodedProblem(StatusCodes.Status409Conflict, "The capacity must be at least the number of reservations.", outcome.ToString());
            default:
                throw new UnreachableException($"ChangeClassSessionCapacityOutcome.{outcome} has no status code.");
        }
    }

    /// <summary>Who is on a class session (#1024): the members who have a reservation, and the waitlist by position. Ids only: Membership knows the names.</summary>
    /// <param name="id">The class session.</param>
    /// <param name="getParticipants">Reads the class session.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <response code="403">The token has neither the role Træner nor Admin.</response>
    /// <response code="404">No such class session (code ClassSessionNotFound).</response>
    [HttpGet("{id:guid}/participants")]
    [ProblemCodes(StatusCodes.Status404NotFound, nameof(CancelClassSessionOutcome.ClassSessionNotFound))]
    [Authorize(Roles = FitLifeRoles.Traener + "," + FitLifeRoles.Admin)]
    [ProducesResponseType<ParticipantsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<Results<Ok<ParticipantsResponse>, ProblemHttpResult>> GetParticipants(Guid id, [FromServices] GetParticipantsQueryHandler getParticipants, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(getParticipants);
        Participants? participants = await getParticipants.Handle(new GetParticipantsQuery(id), cancellationToken).ConfigureAwait(false);
        if (participants is null)
        {
            return CodedProblem(StatusCodes.Status404NotFound, "No such class session.", nameof(CancelClassSessionOutcome.ClassSessionNotFound));
        }

        return TypedResults.Ok(new ParticipantsResponse(
            [.. participants.ReservedMemberIds.Select(memberId => new ParticipantReservationResponse(memberId))],
            [.. participants.WaitlistEntries.Select(entry => new ParticipantWaitlistEntryResponse(entry.MemberId, entry.Position))]));
    }

    private static ProblemHttpResult CancellationProblem(int status, string title, CancelClassSessionOutcome outcome)
    {
        return CodedProblem(status, title, outcome.ToString());
    }

    private static ProblemHttpResult CodedProblem(int status, string title, string code)
    {
        return TypedResults.Problem(
            statusCode: status,
            title: title,
            extensions: new Dictionary<string, object?>(StringComparer.Ordinal) { [ReservationProblems.CodeExtension] = code });
    }

    private static ClassSessionResponse ToResponse(ClassSessionSummary summary)
    {
        return new ClassSessionResponse(
            summary.Id,
            summary.CenterId,
            summary.CenterName,
            summary.ClassTypeId,
            summary.ClassTypeName,
            summary.InstructorName,
            summary.StartTime,
            summary.DurationMinutes,
            summary.Capacity,
            summary.FreeSeats,
            summary.IsCancelled);
    }
}
