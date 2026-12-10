using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;
using TrainingService.Domain;

namespace TrainingService.Repositories;

/// <summary>The reads of members' helbredsdata in the <c>healthDataReads</c> collection, one document per read (#1112).</summary>
/// <param name="database">The service's database.</param>
public sealed class MongoHealthDataReadLog(IMongoDatabase database) : IHealthDataReadLog
{
    private readonly IMongoCollection<ReadDocument> _reads = database.GetCollection<ReadDocument>("healthDataReads");

    /// <inheritdoc />
    public Task AddAsync(HealthDataRead read, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(read);
        return _reads.InsertOneAsync(
            new ReadDocument { MemberId = read.MemberId, ReadBy = read.ReadBy, ReadAt = read.ReadAt.UtcDateTime }, options: null, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<HealthDataRead>> ListForMemberAsync(Guid memberId, CancellationToken cancellationToken)
    {
        List<ReadDocument> reads = await _reads.Find(read => read.MemberId == memberId)
            .SortByDescending(read => read.ReadAt)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. reads.Select(read => new HealthDataRead(read.MemberId, read.ReadBy, new DateTimeOffset(DateTime.SpecifyKind(read.ReadAt, DateTimeKind.Utc))))];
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
