using BookingService.Domain;

namespace BookingService.Application;

/// <summary>
/// Answers <see cref="GetClassSessionQuery"/> (#1293): the class session with the names of its centre and class type, as one row of
/// the class schedule. A read: nothing changes and no other service is called.
/// </summary>
public sealed class GetClassSessionQueryHandler
{
    private readonly IClassSessionRepository _classSessions;
    private readonly IReferenceDataRepository _referenceData;

    /// <summary>Creates the handler.</summary>
    /// <param name="classSessions">Where class sessions are stored.</param>
    /// <param name="referenceData">The centres and class types.</param>
    public GetClassSessionQueryHandler(IClassSessionRepository classSessions, IReferenceDataRepository referenceData)
    {
        _classSessions = classSessions;
        _referenceData = referenceData;
    }

    /// <summary>The class session.</summary>
    /// <param name="query">The class session's id.</param>
    /// <param name="cancellationToken">Stops the reads.</param>
    /// <returns>The class session, or null when there is no such class session.</returns>
    public async Task<ClassSessionSummary?> Handle(GetClassSessionQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ClassSession? classSession = await _classSessions.GetByIdAsync(query.ClassSessionId, cancellationToken).ConfigureAwait(false);
        if (classSession is null)
        {
            return null;
        }

        // An unknown centre or class type gives an empty name, as in the class schedule
        string centerName = (await _referenceData.ListCentersAsync(cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(center => center.Id == classSession.CenterId)?.Name ?? "";
        string classTypeName = (await _referenceData.ListClassTypesAsync(cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(classType => classType.Id == classSession.ClassTypeId)?.Name ?? "";
        return ClassSessionSummary.Of(classSession, centerName, classTypeName);
    }
}
