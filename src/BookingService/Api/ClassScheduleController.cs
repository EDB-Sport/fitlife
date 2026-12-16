using System.Diagnostics;
using BookingService.Application;
using BookingService.Domain;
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

    /// <summary>
    /// Lists the class sessions of a window of days, of a centre and a class type, or of all of them, by start, with names and
    /// free seats. No login needed. Without a window it answers today and the next 27 days, the days a member can reserve ahead (#1205).
    /// </summary>
    /// <remarks>Only class sessions that are upcoming and start inside the window. A cancelled one has no free seats. An unknown centre or class type has an empty name.</remarks>
    /// <param name="centerId">The centre; leave it out for every centre.</param>
    /// <param name="classTypeId">The class type; leave it out for every class type. An unknown one gives an empty list (#1030).</param>
    /// <param name="from">The window's first day, as yyyy-MM-dd, a Danish day; leave it out for today in Denmark.</param>
    /// <param name="to">The window's last day, as yyyy-MM-dd, a Danish day, at most 62 days after <paramref name="from"/>; leave it out for 27 days after <paramref name="from"/>.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <response code="400">The window's last day is before its first day (code WindowEndsBeforeStart), or the window is longer than 62 days (code WindowTooLong).</response>
    [HttpGet]
    [AllowAnonymous]
    [ProblemCodes(StatusCodes.Status400BadRequest, nameof(GetClassSessionsOutcome.WindowEndsBeforeStart), nameof(GetClassSessionsOutcome.WindowTooLong))]
    [ProducesResponseType<IReadOnlyList<ClassSessionResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<ActionResult<IReadOnlyList<ClassSessionResponse>>> GetClassSessions(
        [FromQuery] Guid? centerId,
        [FromQuery] Guid? classTypeId,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        CancellationToken cancellationToken)
    {
        GetClassSessionsResult result = await _classSchedule.Handle(new GetClassSessionsQuery(centerId, classTypeId, from, to), cancellationToken).ConfigureAwait(false);
        switch (result.Outcome)
        {
            case GetClassSessionsOutcome.Listed:
                return Ok(result.ClassSessions.Select(ClassSessionResponse.Of).ToList());
            case GetClassSessionsOutcome.WindowEndsBeforeStart:
                return ReservationProblems.Create(
                    this, StatusCodes.Status400BadRequest, "The window's last day is before its first day.", nameof(GetClassSessionsOutcome.WindowEndsBeforeStart));
            case GetClassSessionsOutcome.WindowTooLong:
                return ReservationProblems.Create(
                    this,
                    StatusCodes.Status400BadRequest,
                    $"The window is longer than {GetClassSessionsQueryHandler.DaysInTheLongestWindow} days.",
                    nameof(GetClassSessionsOutcome.WindowTooLong));
            default:
                throw new UnreachableException($"GetClassSessionsOutcome.{result.Outcome} has no status code.");
        }
    }

    /// <summary>Schedules a class session (#238). It then shows in the class schedule, and members can reserve a seat on it.</summary>
    /// <param name="request">Where, what, with whom, when, how long and how many seats.</param>
    /// <param name="scheduleClassSession">Checks the request and saves the class session.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <response code="400">The start is not after now or over a year ahead (code StartNotInTheFuture or StartTooFarAhead), the capacity or the duration is under 1 or over the limit (code CapacityUnderOne, CapacityOverLimit, DurationUnderOneMinute or DurationOverLimit), the instructor's name is missing or too long (code InstructorNameMissing or InstructorNameTooLong), or it is personal training of another length than 30 minutes or with more than one seat (code PersonalTrainingShape).</response>
    /// <response code="403">The token has neither the role Træner nor Admin, or a Træner chose another account to lead it (code NotYourClassSession).</response>
    /// <response code="404">No such center (code CenterNotFound) or class type (code ClassTypeNotFound).</response>
    /// <response code="409">The instructor leads another class session at that time (code InstructorBusy).</response>
    [HttpPost]
    [Authorize(Roles = FitLifeRoles.Traener + "," + FitLifeRoles.Admin)]
    [Consumes("application/json")]
    [ProblemCodes(StatusCodes.Status403Forbidden, nameof(ScheduleClassSessionOutcome.NotYourClassSession))]
    [ProblemCodes(
        StatusCodes.Status400BadRequest,
        nameof(ScheduleClassSessionOutcome.StartNotInTheFuture),
        nameof(ScheduleClassSessionOutcome.StartTooFarAhead),
        nameof(ScheduleClassSessionOutcome.CapacityUnderOne),
        nameof(ScheduleClassSessionOutcome.CapacityOverLimit),
        nameof(ScheduleClassSessionOutcome.DurationUnderOneMinute),
        nameof(ScheduleClassSessionOutcome.DurationOverLimit),
        nameof(ScheduleClassSessionOutcome.InstructorNameMissing),
        nameof(ScheduleClassSessionOutcome.InstructorNameTooLong),
        nameof(ScheduleClassSessionOutcome.PersonalTrainingShape))]
    [ProblemCodes(StatusCodes.Status404NotFound, nameof(ScheduleClassSessionOutcome.CenterNotFound), nameof(ScheduleClassSessionOutcome.ClassTypeNotFound))]
    [ProblemCodes(StatusCodes.Status409Conflict, nameof(ScheduleClassSessionOutcome.InstructorBusy))]
    [ProducesResponseType<ClassSessionResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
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
            request.Capacity,
            StaffAccountOfToken(),
            request.InstructorAccountId);
        ScheduleClassSessionResult result = await scheduleClassSession.Handle(command, cancellationToken).ConfigureAwait(false);
        if (result is { Outcome: ScheduleClassSessionOutcome.Scheduled, ClassSession: { } classSession })
        {
            return StatusCode(StatusCodes.Status201Created, ClassSessionResponse.Of(classSession));
        }

        return ScheduleProblem(result.Outcome);
    }

    private ObjectResult ScheduleProblem(ScheduleClassSessionOutcome outcome)
    {
        return outcome switch
        {
            ScheduleClassSessionOutcome.StartNotInTheFuture =>
                ReservationProblems.Create(this, StatusCodes.Status400BadRequest, "The start time must be after now.", nameof(ScheduleClassSessionOutcome.StartNotInTheFuture)),
            ScheduleClassSessionOutcome.StartTooFarAhead =>
                ReservationProblems.Create(this, StatusCodes.Status400BadRequest, "The start time must be at most a year ahead.", nameof(ScheduleClassSessionOutcome.StartTooFarAhead)),
            ScheduleClassSessionOutcome.CapacityUnderOne =>
                ReservationProblems.Create(this, StatusCodes.Status400BadRequest, "The capacity must be at least 1.", nameof(ScheduleClassSessionOutcome.CapacityUnderOne)),
            ScheduleClassSessionOutcome.CapacityOverLimit =>
                ReservationProblems.Create(this, StatusCodes.Status400BadRequest, $"The capacity must be at most {Capacity.Max}.", nameof(ScheduleClassSessionOutcome.CapacityOverLimit)),
            ScheduleClassSessionOutcome.DurationUnderOneMinute =>
                ReservationProblems.Create(this, StatusCodes.Status400BadRequest, "The duration must be at least 1 minute.", nameof(ScheduleClassSessionOutcome.DurationUnderOneMinute)),
            ScheduleClassSessionOutcome.DurationOverLimit =>
                ReservationProblems.Create(this, StatusCodes.Status400BadRequest, $"The duration must be at most {ClassSessionDetails.MaxDuration.TotalMinutes} minutes.", nameof(ScheduleClassSessionOutcome.DurationOverLimit)),
            ScheduleClassSessionOutcome.InstructorNameMissing =>
                ReservationProblems.Create(this, StatusCodes.Status400BadRequest, "The instructor's name is missing.", nameof(ScheduleClassSessionOutcome.InstructorNameMissing)),
            ScheduleClassSessionOutcome.InstructorNameTooLong =>
                ReservationProblems.Create(this, StatusCodes.Status400BadRequest, $"The instructor's name must be at most {Instructor.MaxNameLength} characters.", nameof(ScheduleClassSessionOutcome.InstructorNameTooLong)),
            ScheduleClassSessionOutcome.PersonalTrainingShape =>
                ReservationProblems.Create(this, StatusCodes.Status400BadRequest, "Personal training lasts 30 minutes and has one seat.", nameof(ScheduleClassSessionOutcome.PersonalTrainingShape)),
            ScheduleClassSessionOutcome.CenterNotFound =>
                ReservationProblems.Create(this, StatusCodes.Status404NotFound, "No such center.", nameof(ScheduleClassSessionOutcome.CenterNotFound)),
            ScheduleClassSessionOutcome.ClassTypeNotFound =>
                ReservationProblems.Create(this, StatusCodes.Status404NotFound, "No such class type.", nameof(ScheduleClassSessionOutcome.ClassTypeNotFound)),
            ScheduleClassSessionOutcome.NotYourClassSession =>
                ReservationProblems.Create(this, StatusCodes.Status403Forbidden, "A Træner schedules only their own class sessions.", nameof(ScheduleClassSessionOutcome.NotYourClassSession)),
            ScheduleClassSessionOutcome.InstructorBusy =>
                ReservationProblems.Create(this, StatusCodes.Status409Conflict, "The instructor leads another class session at that time.", nameof(ScheduleClassSessionOutcome.InstructorBusy)),
            _ => throw new UnreachableException($"ScheduleClassSessionOutcome.{outcome} has no status code."),
        };
    }

    /// <summary>
    /// Cancels a class session (#239): its reservations and waitlist entries are removed, the class schedule shows it as cancelled
    /// and nobody can reserve a seat on it. The members who had a reservation or a waitlist entry are told through ClassSessionCancelled (#242).
    /// </summary>
    /// <param name="id">The class session.</param>
    /// <param name="cancelClassSession">Cancels and saves the class session.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <response code="403">The token has neither the role Træner nor Admin, or the class session is another Træner's (code NotYourClassSession).</response>
    /// <response code="404">No such class session (code ClassSessionNotFound).</response>
    /// <response code="409">The class session is already cancelled (code ClassSessionAlreadyCancelled), has started (code ClassSessionStarted), or another request changed it at the same time (code ConcurrentChange).</response>
    [HttpPost("{id:guid}/cancellation")]
    [ProblemCodes(StatusCodes.Status403Forbidden, nameof(CancelClassSessionOutcome.NotYourClassSession))]
    [ProblemCodes(StatusCodes.Status404NotFound, nameof(CancelClassSessionOutcome.ClassSessionNotFound))]
    [ProblemCodes(
        StatusCodes.Status409Conflict,
        nameof(CancelClassSessionOutcome.ClassSessionAlreadyCancelled),
        nameof(CancelClassSessionOutcome.ClassSessionStarted),
        nameof(ReserveSeatOutcome.ConcurrentChange))]
    [Authorize(Roles = FitLifeRoles.Traener + "," + FitLifeRoles.Admin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<Results<NoContent, ProblemHttpResult>> PostCancellation(Guid id, [FromServices] CancelClassSessionCommandHandler cancelClassSession, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cancelClassSession);
        CancelClassSessionOutcome outcome = await cancelClassSession.Handle(new CancelClassSessionCommand(id, StaffAccountOfToken()), cancellationToken).ConfigureAwait(false);
        switch (outcome)
        {
            case CancelClassSessionOutcome.Cancelled:
                return TypedResults.NoContent();
            case CancelClassSessionOutcome.ClassSessionNotFound:
                return CancellationProblem(StatusCodes.Status404NotFound, "No such class session.", outcome);
            case CancelClassSessionOutcome.NotYourClassSession:
                return CancellationProblem(StatusCodes.Status403Forbidden, "The class session is another Træner's.", outcome);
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
    /// <response code="400">The new start is over a year ahead (code StartTooFarAhead).</response>
    /// <response code="403">The token has neither the role Træner nor Admin, or the class session is another Træner's (code NotYourClassSession).</response>
    /// <response code="404">No such class session (code ClassSessionNotFound).</response>
    /// <response code="409">The class session is cancelled (code ClassSessionCancelled), has started (code ClassSessionStarted), the new start is not after now (code StartNotInTheFuture), the instructor leads another class session at that time (code InstructorBusy), or another request changed it at the same time (code ConcurrentChange).</response>
    [HttpPut("{id:guid}/start")]
    [ProblemCodes(StatusCodes.Status403Forbidden, nameof(ChangeClassSessionStartOutcome.NotYourClassSession))]
    [ProblemCodes(StatusCodes.Status400BadRequest, nameof(ChangeClassSessionStartOutcome.StartTooFarAhead))]
    [ProblemCodes(StatusCodes.Status404NotFound, nameof(ChangeClassSessionStartOutcome.ClassSessionNotFound))]
    [ProblemCodes(
        StatusCodes.Status409Conflict,
        nameof(ChangeClassSessionStartOutcome.ClassSessionCancelled),
        nameof(ChangeClassSessionStartOutcome.ClassSessionStarted),
        nameof(ChangeClassSessionStartOutcome.StartNotInTheFuture),
        nameof(ChangeClassSessionStartOutcome.InstructorBusy),
        nameof(ReserveSeatOutcome.ConcurrentChange))]
    [Authorize(Roles = FitLifeRoles.Traener + "," + FitLifeRoles.Admin)]
    [Consumes("application/json")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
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
        ChangeClassSessionStartOutcome outcome = await changeStart.Handle(new ChangeClassSessionStartCommand(id, request.StartsAt, StaffAccountOfToken()), cancellationToken).ConfigureAwait(false);
        switch (outcome)
        {
            case ChangeClassSessionStartOutcome.Changed:
                return TypedResults.NoContent();
            case ChangeClassSessionStartOutcome.ClassSessionNotFound:
                return CodedProblem(StatusCodes.Status404NotFound, "No such class session.", outcome.ToString());
            case ChangeClassSessionStartOutcome.NotYourClassSession:
                return CodedProblem(StatusCodes.Status403Forbidden, "The class session is another Træner's.", outcome.ToString());
            case ChangeClassSessionStartOutcome.ClassSessionCancelled:
                return CodedProblem(StatusCodes.Status409Conflict, "The class session is cancelled.", outcome.ToString());
            case ChangeClassSessionStartOutcome.ClassSessionStarted:
                return CodedProblem(StatusCodes.Status409Conflict, "The class session has started.", outcome.ToString());
            case ChangeClassSessionStartOutcome.StartNotInTheFuture:
                return CodedProblem(StatusCodes.Status409Conflict, "The new start time must be after now.", outcome.ToString());
            case ChangeClassSessionStartOutcome.StartTooFarAhead:
                return CodedProblem(StatusCodes.Status400BadRequest, "The new start time must be at most a year ahead.", outcome.ToString());
            case ChangeClassSessionStartOutcome.InstructorBusy:
                return CodedProblem(StatusCodes.Status409Conflict, "The instructor leads another class session at that time.", outcome.ToString());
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
    /// <response code="403">The token has neither the role Træner nor Admin, or the class session is another Træner's (code NotYourClassSession).</response>
    /// <response code="400">The new capacity is over 200 seats (code CapacityOverLimit).</response>
    /// <response code="404">No such class session (code ClassSessionNotFound).</response>
    /// <response code="409">The class session is cancelled (code ClassSessionCancelled), has started (code ClassSessionStarted), the new capacity is under 1 (code CapacityUnderOne) or under the reservations (code CapacityUnderReservations), it is personal training (code PersonalTrainingShape), or another request changed it at the same time (code ConcurrentChange).</response>
    [HttpPut("{id:guid}/capacity")]
    [ProblemCodes(StatusCodes.Status403Forbidden, nameof(ChangeClassSessionCapacityOutcome.NotYourClassSession))]
    [ProblemCodes(StatusCodes.Status400BadRequest, nameof(ChangeClassSessionCapacityOutcome.CapacityOverLimit))]
    [ProblemCodes(StatusCodes.Status404NotFound, nameof(ChangeClassSessionCapacityOutcome.ClassSessionNotFound))]
    [ProblemCodes(
        StatusCodes.Status409Conflict,
        nameof(ChangeClassSessionCapacityOutcome.ClassSessionCancelled),
        nameof(ChangeClassSessionCapacityOutcome.ClassSessionStarted),
        nameof(ChangeClassSessionCapacityOutcome.CapacityUnderOne),
        nameof(ChangeClassSessionCapacityOutcome.CapacityUnderReservations),
        nameof(ChangeClassSessionCapacityOutcome.PersonalTrainingShape),
        nameof(ReserveSeatOutcome.ConcurrentChange))]
    [Authorize(Roles = FitLifeRoles.Traener + "," + FitLifeRoles.Admin)]
    [Consumes("application/json")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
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
        ChangeClassSessionCapacityOutcome outcome = await changeCapacity.Handle(new ChangeClassSessionCapacityCommand(id, request.Capacity, StaffAccountOfToken()), cancellationToken).ConfigureAwait(false);
        switch (outcome)
        {
            case ChangeClassSessionCapacityOutcome.Changed:
                return TypedResults.NoContent();
            case ChangeClassSessionCapacityOutcome.ClassSessionNotFound:
                return CodedProblem(StatusCodes.Status404NotFound, "No such class session.", outcome.ToString());
            case ChangeClassSessionCapacityOutcome.NotYourClassSession:
                return CodedProblem(StatusCodes.Status403Forbidden, "The class session is another Træner's.", outcome.ToString());
            case ChangeClassSessionCapacityOutcome.ClassSessionCancelled:
                return CodedProblem(StatusCodes.Status409Conflict, "The class session is cancelled.", outcome.ToString());
            case ChangeClassSessionCapacityOutcome.ClassSessionStarted:
                return CodedProblem(StatusCodes.Status409Conflict, "The class session has started.", outcome.ToString());
            case ChangeClassSessionCapacityOutcome.CapacityUnderOne:
                return CodedProblem(StatusCodes.Status409Conflict, "The capacity must be at least 1.", outcome.ToString());
            case ChangeClassSessionCapacityOutcome.CapacityOverLimit:
                return CodedProblem(StatusCodes.Status400BadRequest, $"The capacity must be at most {Capacity.Max}.", outcome.ToString());
            case ChangeClassSessionCapacityOutcome.CapacityUnderReservations:
                return CodedProblem(StatusCodes.Status409Conflict, "The capacity must be at least the number of reservations.", outcome.ToString());
            case ChangeClassSessionCapacityOutcome.PersonalTrainingShape:
                return CodedProblem(StatusCodes.Status409Conflict, "Personal training always has one seat.", outcome.ToString());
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

        return TypedResults.Ok(ParticipantsResponse.Of(participants));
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

    private StaffAccount StaffAccountOfToken()
    {
        return new StaffAccount(User.GetAccountId(), User.IsInRole(FitLifeRoles.Admin));
    }
}
