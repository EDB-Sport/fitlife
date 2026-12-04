using BookingService.Application;
using BookingService.Domain;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;

namespace BookingService.Repositories;

/// <summary>
/// Stores <see cref="ClassSession"/> aggregates in the <c>classSessions</c> collection. A save writes a class session only when
/// the stored version is the one it was read at, so a save on a stale copy is refused. The change's integration events are
/// appended to the same document in the same write (#980), so both are stored or neither is: MongoDB writes one document
/// atomically, and no transaction is needed.
/// </summary>
public sealed class ClassSessionRepository : IClassSessionRepository
{
    /// <summary>The instructor of a class session stored before #252, which had none (#396).</summary>
    internal const string InstructorNameStoredBeforeInstructors = "Unknown";

    /// <summary>The duration of a class session stored before #252, which had none: the seeder's 60 minutes (#396).</summary>
    internal static readonly TimeSpan DurationStoredBeforeInstructors = TimeSpan.FromMinutes(60);

    /// <summary>The element of <see cref="ClassSessionDocument.PendingEvents"/>, which a save appends to and never sets.</summary>
    private static readonly string PendingEventsElement =
        BsonClassMap.LookupClassMap(typeof(ClassSessionDocument)).GetMemberMap(nameof(ClassSessionDocument.PendingEvents)).ElementName;

    private readonly IMongoCollection<ClassSessionDocument> _collection;
    private readonly ClassSessionIndexes _indexes;

    /// <summary>Creates the repository on the service's own database.</summary>
    /// <param name="database">The Booking database.</param>
    /// <param name="indexes">Creates the member-lookup indexes once per process (#1192).</param>
    public ClassSessionRepository(IMongoDatabase database, ClassSessionIndexes indexes)
    {
        _collection = database.GetCollection<ClassSessionDocument>("classSessions");
        _indexes = indexes;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ClassSession>> ListAsync(Guid? centerId, DateTimeOffset startsAfter, CancellationToken cancellationToken)
    {
        await _indexes.EnsureAsync().ConfigureAwait(false);
        FilterDefinition<ClassSessionDocument> filter = Builders<ClassSessionDocument>.Filter.Gt(document => document.StartTime, startsAfter.UtcDateTime);
        if (centerId is { } id)
        {
            filter &= Builders<ClassSessionDocument>.Filter.Eq(document => document.CenterId, id);
        }

        List<ClassSessionDocument> documents = await _collection.Find(filter)
            .SortBy(document => document.StartTime)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return documents.ConvertAll(Read);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ClassSession>> ListInWindowAsync(
        Guid? centerId, Guid? classTypeId, DateTimeOffset from, DateTimeOffset until, CancellationToken cancellationToken)
    {
        await _indexes.EnsureAsync().ConfigureAwait(false);
        FilterDefinitionBuilder<ClassSessionDocument> filters = Builders<ClassSessionDocument>.Filter;
        FilterDefinition<ClassSessionDocument> filter = filters.Gte(document => document.StartTime, from.UtcDateTime)
            & filters.Lt(document => document.StartTime, until.UtcDateTime);
        if (centerId is { } id)
        {
            filter &= filters.Eq(document => document.CenterId, id);
        }

        if (classTypeId is { } classType)
        {
            filter &= filters.Eq(document => document.ClassTypeId, classType);
        }

        List<ClassSessionDocument> documents = await _collection.Find(filter)
            .SortBy(document => document.StartTime)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return documents.ConvertAll(Read);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ClassSession>> GetUpcomingForMemberAsync(Guid memberId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await _indexes.EnsureAsync().ConfigureAwait(false);
        FilterDefinitionBuilder<ClassSessionDocument> filters = Builders<ClassSessionDocument>.Filter;
        FilterDefinition<ClassSessionDocument> filter = filters.Gt(document => document.StartTime, now.UtcDateTime)
            & (filters.ElemMatch(document => document.Reservations, reservation => reservation.MemberId == memberId)
                | filters.AnyEq(document => document.Waitlist, memberId));
        List<ClassSessionDocument> documents = await _collection.Find(filter)
            .SortBy(document => document.StartTime)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return documents.ConvertAll(Read);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ClassSession>> ListByInstructorAsync(string instructorAccountId, DateTimeOffset startsAfter, CancellationToken cancellationToken)
    {
        await _indexes.EnsureAsync().ConfigureAwait(false);
        DateTime after = startsAfter.UtcDateTime;
        List<ClassSessionDocument> documents = await _collection.Find(document => document.InstructorAccountId == instructorAccountId && document.StartTime > after)
            .SortBy(document => document.StartTime)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return documents.ConvertAll(Read);
    }

    /// <inheritdoc />
    public async Task<ClassSession?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        await _indexes.EnsureAsync().ConfigureAwait(false);
        ClassSessionDocument? document = await _collection.Find(candidate => candidate.Id == id)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (document is null)
        {
            return null;
        }

        return Read(document);
    }

    /// <inheritdoc />
    public async Task AddAsync(ClassSession classSession, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(classSession);
        await _indexes.EnsureAsync().ConfigureAwait(false);
        await _collection.InsertOneAsync(Write(classSession, version: 1), cancellationToken: cancellationToken).ConfigureAwait(false);
        classSession.Version = 1;
    }

    /// <inheritdoc />
    public Task SaveAsync(ClassSession classSession, CancellationToken cancellationToken)
    {
        return SaveAsync(classSession, [], cancellationToken);
    }

    /// <inheritdoc />
    public async Task SaveAsync(ClassSession classSession, IReadOnlyList<PendingEvent> pendingEvents, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(classSession);
        ArgumentNullException.ThrowIfNull(pendingEvents);
        await _indexes.EnsureAsync().ConfigureAwait(false);
        int version = classSession.Version;

        // Every field is set, as a replace would, except the pending events: they are appended, so an event the job hasn't
        // removed yet stays, and one it has removed since this copy was read doesn't come back
        var fields = Write(classSession, version + 1).ToBsonDocument();
        fields.Remove("_id");
        fields.Remove(PendingEventsElement);
        UpdateDefinition<ClassSessionDocument> update = Builders<ClassSessionDocument>.Update.Combine(
            new BsonDocumentUpdateDefinition<ClassSessionDocument>(new BsonDocument("$set", fields)),
            Builders<ClassSessionDocument>.Update.PushEach(document => document.PendingEvents, pendingEvents.Select(PendingEventRepository.Write)));
        UpdateResult result = await _collection.UpdateOneAsync(
                candidate => candidate.Id == classSession.Id && candidate.Version == version,
                update,
                cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        if (result.MatchedCount == 0)
        {
            throw new ConcurrencyConflictException($"Class session {classSession.Id} was saved by another request since version {version} was read.");
        }

        classSession.Version = version + 1;
    }

    private static ClassSession Read(ClassSessionDocument document)
    {
        // A document stored before #252 has no instructor and no duration, which the domain rejects: read it with the defaults
        string instructorName = document.InstructorName;
        if (string.IsNullOrWhiteSpace(instructorName))
        {
            instructorName = InstructorNameStoredBeforeInstructors;
        }

        TimeSpan duration = document.Duration;
        if (duration <= TimeSpan.Zero)
        {
            duration = DurationStoredBeforeInstructors;
        }

        var classSession = new ClassSession(
            document.Id,
            new Capacity(document.Capacity),
            new DateTimeOffset(DateTime.SpecifyKind(document.StartTime, DateTimeKind.Utc)),
            new ClassSessionDetails(document.CenterId, document.ClassTypeId, new Instructor(instructorName, document.InstructorAccountId), duration))
        {
            Version = document.Version,
        };
        classSession.Restore(
            document.IsCancelled,
            document.Reservations.Select(ReadReservation),
            document.Waitlist.Select(memberId => new WaitlistEntry(memberId)));
        return classSession;
    }

    private static Reservation ReadReservation(ReservationDocument document)
    {
        // A reservation stored before #192 has no id: it gets one here, which the next save stores
        Guid id = document.Id;
        if (id == Guid.Empty)
        {
            id = Guid.NewGuid();
        }

        return new Reservation(id, document.MemberId, document.IsFromWaitlist, document.IsFromBeforeAChangedStart);
    }

    private static ClassSessionDocument Write(ClassSession classSession, int version)
    {
        return new ClassSessionDocument
        {
            Id = classSession.Id,
            CenterId = classSession.CenterId,
            ClassTypeId = classSession.ClassTypeId,
            InstructorName = classSession.Details.Instructor.Name,
            InstructorAccountId = classSession.Details.Instructor.AccountId,
            Duration = classSession.Details.Duration,
            Capacity = classSession.Capacity.Value,
            StartTime = classSession.StartTime.UtcDateTime,
            IsCancelled = classSession.IsCancelled,
            Reservations = classSession.Reservations
                .Select(reservation => new ReservationDocument
                {
                    Id = reservation.Id,
                    MemberId = reservation.MemberId,
                    IsFromWaitlist = reservation.IsFromWaitlist,
                    IsFromBeforeAChangedStart = reservation.IsFromBeforeAChangedStart,
                })
                .ToList(),
            Waitlist = classSession.Waitlist.Select(waitlistEntry => waitlistEntry.MemberId).ToList(),
            Version = version,
        };
    }
}
