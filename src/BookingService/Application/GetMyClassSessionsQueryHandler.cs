using BookingService.Domain;

namespace BookingService.Application;

/// <summary>Answers <see cref="GetMyClassSessionsQuery"/> (#1143): the upcoming class sessions the account leads, by start, without the cancelled ones.</summary>
public sealed class GetMyClassSessionsQueryHandler
{
    private readonly IClassSessionRepository _classSessions;
    private readonly IReferenceDataRepository _referenceData;
    private readonly TimeProvider _clock;

    /// <summary>Creates the handler.</summary>
    /// <param name="classSessions">Where class sessions are stored.</param>
    /// <param name="referenceData">The centres and class types.</param>
    /// <param name="clock">Tells the time now.</param>
    public GetMyClassSessionsQueryHandler(IClassSessionRepository classSessions, IReferenceDataRepository referenceData, TimeProvider clock)
    {
        _classSessions = classSessions;
        _referenceData = referenceData;
        _clock = clock;
    }

    /// <summary>The class sessions the account leads.</summary>
    /// <param name="query">The account.</param>
    /// <param name="cancellationToken">Stops the queries.</param>
    public async Task<IReadOnlyList<MyClassSession>> Handle(GetMyClassSessionsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        IReadOnlyList<ClassSession> led = await _classSessions.ListByInstructorAsync(query.AccountId, _clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        var centers = (await _referenceData.ListCentersAsync(cancellationToken).ConfigureAwait(false))
            .ToDictionary(center => center.Id, center => center.Name);
        var classTypes = (await _referenceData.ListClassTypesAsync(cancellationToken).ConfigureAwait(false))
            .ToDictionary(classType => classType.Id, classType => classType.Name);
        return led
            .Where(classSession => !classSession.IsCancelled)
            .Select(classSession => new MyClassSession(
                ClassSessionSummary.Of(
                    classSession,
                    centers.GetValueOrDefault(classSession.CenterId, ""),
                    classTypes.GetValueOrDefault(classSession.ClassTypeId, "")),
                Participants.Of(classSession)))
            .ToList();
    }
}
