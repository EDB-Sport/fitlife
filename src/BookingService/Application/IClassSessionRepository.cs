using BookingService.Domain;

namespace BookingService.Application;

/// <summary>The one repository of the <see cref="ClassSession"/> aggregate (METHODOLOGY §11.2 rule 4). The MongoDB class is <c>Repositories/ClassSessionRepository</c>.</summary>
public interface IClassSessionRepository
{
    /// <summary>The class sessions that start after a moment, by start time, of one centre or, without a centre, of all of them.</summary>
    /// <param name="centerId">The centre, or null for every centre.</param>
    /// <param name="startsAfter">Only class sessions that start later than this.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    Task<IReadOnlyList<ClassSession>> ListAsync(Guid? centerId, DateTimeOffset startsAfter, CancellationToken cancellationToken);

    /// <summary>
    /// The class sessions that start inside a window of time, by start time, of one centre and one class type or, without them,
    /// of all of them (#1205). Both filters are the MongoDB query's: nothing is filtered after it.
    /// </summary>
    /// <param name="centerId">The centre, or null for every centre.</param>
    /// <param name="classTypeId">The class type, or null for every class type.</param>
    /// <param name="from">The window's first moment, included.</param>
    /// <param name="until">The window's end, not included.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    Task<IReadOnlyList<ClassSession>> ListInWindowAsync(
        Guid? centerId, Guid? classTypeId, DateTimeOffset from, DateTimeOffset until, CancellationToken cancellationToken);

    /// <summary>
    /// The class sessions that start after a moment where the member has a reservation or a waitlist entry (#265). Nothing
    /// else filters them: a member's own list, so no centre.
    /// </summary>
    /// <param name="memberId">The member.</param>
    /// <param name="now">Only class sessions that start later than this.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    Task<IReadOnlyList<ClassSession>> GetUpcomingForMemberAsync(Guid memberId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>The class sessions an account leads that start after a moment, by start time; cancelled ones too (#1143).</summary>
    /// <param name="instructorAccountId">The Træner's account.</param>
    /// <param name="startsAfter">Only class sessions that start later than this.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    Task<IReadOnlyList<ClassSession>> ListByInstructorAsync(string instructorAccountId, DateTimeOffset startsAfter, CancellationToken cancellationToken);

    /// <summary>One class session, or null when there is none with that id.</summary>
    /// <param name="id">The class session's id.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    Task<ClassSession?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Stores a new class session.</summary>
    /// <param name="classSession">The class session.</param>
    /// <param name="cancellationToken">Stops the write.</param>
    Task AddAsync(ClassSession classSession, CancellationToken cancellationToken);

    /// <summary>
    /// Stores the changes to a class session read with <see cref="GetByIdAsync"/>. When another request saved the class session
    /// in the meantime, nothing is stored and <see cref="ConcurrencyConflictException"/> is thrown: then the caller reads it again.
    /// </summary>
    /// <param name="classSession">The changed class session.</param>
    /// <param name="cancellationToken">Stops the write.</param>
    Task SaveAsync(ClassSession classSession, CancellationToken cancellationToken);

    /// <summary>
    /// Stores the changes to a class session and the integration events of that change in the same write (#980), so both are
    /// stored or neither is; <c>Jobs/PendingEventsJob</c> publishes the events. A save on a stale copy stores nothing, as
    /// <see cref="SaveAsync(ClassSession, CancellationToken)"/> does.
    /// </summary>
    /// <param name="classSession">The changed class session.</param>
    /// <param name="pendingEvents">The change's events, in the order they are to be published.</param>
    /// <param name="cancellationToken">Stops the write.</param>
    Task SaveAsync(ClassSession classSession, IReadOnlyList<PendingEvent> pendingEvents, CancellationToken cancellationToken);
}
