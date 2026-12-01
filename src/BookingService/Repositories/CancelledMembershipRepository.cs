using BookingService.Application;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace BookingService.Repositories;

/// <summary>
/// Stores <see cref="CancelledMembership"/> in the <c>cancelledMemberships</c> collection, one document per member, until its
/// last training day has passed (#913).
/// </summary>
public sealed class CancelledMembershipRepository : ICancelledMembershipRepository
{
    private readonly IMongoCollection<CancelledMembershipDocument> _collection;

    /// <summary>Creates the repository on the service's own database.</summary>
    /// <param name="database">The Booking database.</param>
    public CancelledMembershipRepository(IMongoDatabase database)
    {
        _collection = database.GetCollection<CancelledMembershipDocument>("cancelledMemberships");
    }

    /// <inheritdoc />
    public Task SaveAsync(CancelledMembership cancelledMembership, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cancelledMembership);
        var document = new CancelledMembershipDocument
        {
            MemberId = cancelledMembership.MemberId,
            LastTrainingDay = cancelledMembership.LastTrainingDay.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
        };
        return _collection.ReplaceOneAsync(
            stored => stored.MemberId == cancelledMembership.MemberId,
            document,
            new ReplaceOptions { IsUpsert = true },
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<CancelledMembership>> ListEndedAsync(DateOnly today, CancellationToken cancellationToken)
    {
        var start = today.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        List<CancelledMembershipDocument> documents = await _collection.Find(stored => stored.LastTrainingDay < start)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return documents.ConvertAll(document => new CancelledMembership(document.MemberId, DateOnly.FromDateTime(document.LastTrainingDay)));
    }

    /// <inheritdoc />
    public Task RemoveAsync(Guid memberId, CancellationToken cancellationToken)
    {
        return _collection.DeleteOneAsync(stored => stored.MemberId == memberId, cancellationToken);
    }

    /// <summary>How a cancelled membership is stored: the member id as the key, and the last training day at midnight UTC.</summary>
    [BsonIgnoreExtraElements]
    internal sealed class CancelledMembershipDocument
    {
        [BsonId]
        public Guid MemberId { get; init; }

        public DateTime LastTrainingDay { get; init; }
    }
}
