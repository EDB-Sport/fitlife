using BookingService.Application;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace BookingService.Repositories;

/// <summary>
/// Stores <see cref="CancelledMembership"/> in the <c>cancelledMemberships</c> collection, one document per member, until its
/// last training day has passed (#913), with the member's latest withdrawal (#1290). Each rule is one conditional update, so
/// the cancellation and the withdrawal can be handled at the same time.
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
    public async Task SaveAsync(CancelledMembership cancelledMembership, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cancelledMembership);
        FilterDefinitionBuilder<CancelledMembershipDocument> where = Builders<CancelledMembershipDocument>.Filter;
        FilterDefinition<CancelledMembershipDocument> filter = where.Eq(stored => stored.MemberId, cancelledMembership.MemberId);
        DateTime? cancelledAt = cancelledMembership.CancelledAt?.UtcDateTime;
        if (cancelledAt is { } at)
        {
            // Not when the member took a cancellation back since, nor over a cancellation made after this one (#1290)
            filter &= (where.Eq(stored => stored.WithdrawnAt, null) | where.Lt(stored => stored.WithdrawnAt, at))
                & (where.Eq(stored => stored.CancelledAt, null) | where.Lte(stored => stored.CancelledAt, at));
        }

        UpdateDefinition<CancelledMembershipDocument> update = Builders<CancelledMembershipDocument>.Update
            .Set(stored => stored.LastTrainingDay, cancelledMembership.LastTrainingDay.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc))
            .Set(stored => stored.CancelledAt, cancelledAt);
        try
        {
            await _collection.UpdateOneAsync(filter, update, new UpdateOptions { IsUpsert = true }, cancellationToken).ConfigureAwait(false);
        }
        catch (MongoWriteException exception) when (exception.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            // The member's document is there (stored before, or just now by a withdrawal) and the filter left it out: once more
            // without inserting, so the filter decides on what is stored now
            await _collection.UpdateOneAsync(filter, update, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async Task WithdrawAsync(Guid memberId, DateTimeOffset withdrawnAt, CancellationToken cancellationToken)
    {
        DateTime at = withdrawnAt.UtcDateTime;
        UpdateDefinitionBuilder<CancelledMembershipDocument> change = Builders<CancelledMembershipDocument>.Update;
        FilterDefinitionBuilder<CancelledMembershipDocument> where = Builders<CancelledMembershipDocument>.Filter;

        // First the moment, so a cancellation from before it that is saved from now on is left out; then what it takes back
        try
        {
            await _collection.UpdateOneAsync(
                stored => stored.MemberId == memberId, change.Max(stored => stored.WithdrawnAt, at), new UpdateOptions { IsUpsert = true }, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (MongoWriteException exception) when (exception.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            // A cancellation of the same member was inserted at the same time: the document is there now
            await _collection.UpdateOneAsync(stored => stored.MemberId == memberId, change.Max(stored => stored.WithdrawnAt, at), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }

        await _collection.UpdateOneAsync(
            where.Eq(stored => stored.MemberId, memberId) & (where.Eq(stored => stored.CancelledAt, null) | where.Lte(stored => stored.CancelledAt, at)),
            Forget(),
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<CancelledMembership>> ListEndedAsync(DateOnly today, CancellationToken cancellationToken)
    {
        var start = today.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        List<CancelledMembershipDocument> documents = await _collection.Find(stored => stored.LastTrainingDay != null && stored.LastTrainingDay < start)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return [.. documents.Where(document => document.LastTrainingDay is not null).Select(document => new CancelledMembership(
            document.MemberId,
            DateOnly.FromDateTime(document.LastTrainingDay.GetValueOrDefault()),
            document.CancelledAt is { } cancelledAt ? new DateTimeOffset(DateTime.SpecifyKind(cancelledAt, DateTimeKind.Utc)) : null))];
    }

    /// <inheritdoc />
    public Task RemoveAsync(Guid memberId, CancellationToken cancellationToken)
    {
        // The latest withdrawal stays, so a late cancellation from before it is still left out (#1290)
        return _collection.UpdateOneAsync(stored => stored.MemberId == memberId, Forget(), cancellationToken: cancellationToken);
    }

    private static UpdateDefinition<CancelledMembershipDocument> Forget()
    {
        return Builders<CancelledMembershipDocument>.Update
            .Set(stored => stored.LastTrainingDay, null)
            .Set(stored => stored.CancelledAt, null);
    }

    /// <summary>
    /// How a cancelled membership is stored: the member id as the key, the last training day at midnight UTC and when it was
    /// cancelled, both null when there is none, and the member's latest withdrawal (#1290).
    /// </summary>
    [BsonIgnoreExtraElements]
    internal sealed class CancelledMembershipDocument
    {
        [BsonId]
        public Guid MemberId { get; init; }

        public DateTime? LastTrainingDay { get; init; }

        public DateTime? CancelledAt { get; init; }

        public DateTime? WithdrawnAt { get; init; }
    }
}
