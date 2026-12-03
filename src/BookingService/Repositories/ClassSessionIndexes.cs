using MongoDB.Bson;
using MongoDB.Driver;

namespace BookingService.Repositories;

/// <summary>
/// The indexes of <c>classSessions</c> for a member's upcoming class sessions (#1192): one on the members of the reservations and
/// one on the waitlist, each with the start, so <see cref="ClassSessionRepository.GetUpcomingForMemberAsync"/> doesn't read every
/// class session ever scheduled. One instance per process, as the repository is created per request: the indexes are created
/// once, and again after a creation that failed (MongoDB not answering yet), as Membership's unique account id index is.
/// </summary>
/// <param name="database">The Booking database.</param>
public sealed class ClassSessionIndexes(IMongoDatabase database)
{
    private readonly IMongoCollection<BsonDocument> _classSessions = database.GetCollection<BsonDocument>("classSessions");
    private readonly Lock _lock = new();
    private Task? _created;

    /// <summary>Creates the indexes, the first time it is called, or again after a creation that failed.</summary>
    /// <returns>A task that completes when the indexes exist.</returns>
    public Task CreateAsync()
    {
        lock (_lock)
        {
            if (_created is null || _created.IsFaulted || _created.IsCanceled)
            {
                IndexKeysDefinitionBuilder<BsonDocument> keys = Builders<BsonDocument>.IndexKeys;
                _created = _classSessions.Indexes.CreateManyAsync(
                [
                    new CreateIndexModel<BsonDocument>(
                        keys.Ascending("Reservations.MemberId").Ascending("StartTime"),
                        new CreateIndexOptions { Name = "reservations_memberId_startTime" }),
                    new CreateIndexModel<BsonDocument>(
                        keys.Ascending("Waitlist").Ascending("StartTime"),
                        new CreateIndexOptions { Name = "waitlist_startTime" }),
                ]);
            }

            return _created;
        }
    }
}
