using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;
using TrainingService.Domain;

namespace TrainingService.Repositories;

/// <summary>The reads of members' helbredsdata in the <c>healthDataReads</c> collection, one document per read (#1112).</summary>
/// <param name="database">The service's database.</param>
public sealed class MongoHealthDataReadLog(IMongoDatabase database) : IHealthDataReadLog
{
    /// <summary>The index on the member id and read time: a member's reads, newest first (#1333).</summary>
    private const string MemberIdReadAtIndexName = "memberId_readAt";

    private readonly IMongoCollection<ReadDocument> _reads = database.GetCollection<ReadDocument>("healthDataReads");
    private readonly Lock _indexLock = new();
    private Task? _index;

    /// <inheritdoc />
    public async Task AddAsync(HealthDataRead read, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(read);
        await MemberIdReadAtIndexAsync().ConfigureAwait(false);
        await _reads.InsertOneAsync(
            new ReadDocument { MemberId = read.MemberId, ReadBy = read.ReadBy, ReadAt = read.ReadAt.UtcDateTime }, options: null, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<HealthDataRead>> ListForMemberAsync(Guid memberId, CancellationToken cancellationToken)
    {
        await MemberIdReadAtIndexAsync().ConfigureAwait(false);
        List<ReadDocument> reads = await _reads.Find(read => read.MemberId == memberId)
            .SortByDescending(read => read.ReadAt)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. reads.Select(read => new HealthDataRead(read.MemberId, read.ReadBy, new DateTimeOffset(DateTime.SpecifyKind(read.ReadAt, DateTimeKind.Utc))))];
    }

    /// <summary>
    /// Creates the member-id and read-time index once per process, as the unique account-id index on <c>members</c>
    /// (#170). A creation that failed (MongoDB not answering yet) is tried again on the next use, instead of failing
    /// until the service restarts, and a database that already has the index keeps it (#1333).
    /// </summary>
    private Task MemberIdReadAtIndexAsync()
    {
        lock (_indexLock)
        {
            if (_index is null || _index.IsFaulted || _index.IsCanceled)
            {
                _index = _reads.Indexes.CreateOneAsync(new CreateIndexModel<ReadDocument>(
                    Builders<ReadDocument>.IndexKeys
                        .Ascending(read => read.MemberId)
                        .Descending(read => read.ReadAt),
                    new CreateIndexOptions { Name = MemberIdReadAtIndexName }));
            }

            return _index;
        }
    }

    /// <summary>A read as stored, with the time as a BSON date (UTC).</summary>
    private sealed class ReadDocument
    {
        [BsonId]
        public ObjectId Id { get; init; }

        [BsonGuidRepresentation(GuidRepresentation.Standard)]
        public Guid MemberId { get; init; }

        [BsonGuidRepresentation(GuidRepresentation.Standard)]
        public Guid ReadBy { get; init; }

        public DateTime ReadAt { get; init; }
    }
}
