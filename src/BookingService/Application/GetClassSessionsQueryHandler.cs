using BookingService.Domain;

namespace BookingService.Application;

/// <summary>
/// Answers <see cref="GetClassSessionsQuery"/>: the upcoming class sessions of a window of days, by start, with the names of
/// their centre and class type. Without a window it answers today and the next 27 days, the reservation window (#1205).
/// </summary>
public sealed class GetClassSessionsQueryHandler
{
    /// <summary>The longest window the class schedule answers, in days (#1205).</summary>
    public const int DaysInTheLongestWindow = 62;

    private readonly IClassSessionRepository _classSessions;
    private readonly IReferenceDataRepository _referenceData;
    private readonly TimeProvider _clock;

    /// <summary>Creates the handler.</summary>
    /// <param name="classSessions">Where class sessions are stored.</param>
    /// <param name="referenceData">The centres and class types.</param>
    /// <param name="clock">Tells the time now.</param>
    public GetClassSessionsQueryHandler(IClassSessionRepository classSessions, IReferenceDataRepository referenceData, TimeProvider clock)
    {
        _classSessions = classSessions;
        _referenceData = referenceData;
        _clock = clock;
    }

    /// <summary>The class schedule of the window, or why the window isn't answered.</summary>
    /// <param name="query">Which centre, which class type and which days.</param>
    /// <param name="cancellationToken">Stops the queries.</param>
    public async Task<GetClassSessionsResult> Handle(GetClassSessionsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        DateTimeOffset now = _clock.GetUtcNow();
        DateOnly firstDay = query.From ?? DateOnly.FromDateTime(now.UtcDateTime);
        DateOnly lastDay = query.To ?? firstDay.AddDays(DaysInTheReservationWindow - 1);
        if (lastDay < firstDay)
        {
            return GetClassSessionsResult.Without(GetClassSessionsOutcome.WindowEndsBeforeStart);
        }

        if (lastDay.DayNumber - firstDay.DayNumber + 1 > DaysInTheLongestWindow)
        {
            return GetClassSessionsResult.Without(GetClassSessionsOutcome.WindowTooLong);
        }

        // The class schedule is of what is upcoming: a window that begins before now begins just after now, because a class
        // session that starts this instant is not upcoming (strictly after, as before #1205)
        DateTimeOffset windowStart = DayStart(firstDay);
        IReadOnlyList<ClassSession> classSessions = await _classSessions.ListInWindowAsync(
                query.CenterId,
                query.ClassTypeId,
                windowStart > now ? windowStart : now.AddMilliseconds(1),
                DayStart(lastDay.AddDays(1)),
                cancellationToken)
            .ConfigureAwait(false);
        var centers = (await _referenceData.ListCentersAsync(cancellationToken).ConfigureAwait(false))
            .ToDictionary(center => center.Id, center => center.Name);
        var classTypes = (await _referenceData.ListClassTypesAsync(cancellationToken).ConfigureAwait(false))
            .ToDictionary(classType => classType.Id, classType => classType.Name);
        return new GetClassSessionsResult(
            GetClassSessionsOutcome.Listed,
            classSessions
                .Select(classSession => ClassSessionSummary.Of(
                    classSession,
                    centers.GetValueOrDefault(classSession.CenterId, ""),
                    classTypes.GetValueOrDefault(classSession.ClassTypeId, "")))
                .ToList());
    }

    private static int DaysInTheReservationWindow => (int)ClassSession.HowFarAheadMembersCanReserve.TotalDays;

    // The window's days are UTC days: the portal shows a class session's start as Booking sends it, so its days are these
    private static DateTimeOffset DayStart(DateOnly day)
    {
        return new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
    }
}
