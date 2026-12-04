using MongoDB.Driver;

namespace BookingService.Repositories;

/// <summary>
/// Creates the member-lookup indexes on <c>classSessions</c> once per process (#1192). It is a singleton because the
/// repository is scoped: one creation per process, as the unique account-id index on <c>members</c> (#170), not one per
/// request. A creation that failed (MongoDB not answering yet) is tried again on the next call.
/// </summary>
public sealed class ClassSessionIndexes
{
    /// <summary>The index on <c>Reservations.MemberId</c> and <c>StartTime</c>: one member's reservations, by start.</summary>
    private const string ReservationsMemberIdStartTimeIndexName = "reservationsMemberId_startTime";

    /// <summary>The index on <c>Waitlist</c> and <c>StartTime</c>: the class sessions one member waits for, by start.</summary>
    private const string WaitlistStartTimeIndexName = "waitlist_startTime";

    private readonly IMongoCollection<ClassSessionDocument> _classSessions;
    private readonly Lock _indexLock = new();
    private Task? _indexes;

    /// <summary>Gets ready to create the indexes on the service's <c>classSessions</c> collection.</summary>
    /// <param name="database">The Booking database.</param>
    public ClassSessionIndexes(IMongoDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        _classSessions = database.GetCollection<ClassSessionDocument>("classSessions");
    }

    /// <summary>Creates the indexes once per process, and again after a failed creation.</summary>
    /// <returns>The creation, done once the indexes are there.</returns>
    public Task EnsureAsync()
    {
        lock (_indexLock)
        {
            if (_indexes is null || _indexes.IsFaulted || _indexes.IsCanceled)
            {
                _indexes = CreateAsync();
            }

            return _indexes;
        }
    }

    private Task<IEnumerable<string>> CreateAsync()
    {
        // Both ascending, so each branch of the lookup's $or finds one member's class sessions by start in the index, as
        // does its sort
        return _classSessions.Indexes.CreateManyAsync(
        [
            new CreateIndexModel<ClassSessionDocument>(
                Builders<ClassSessionDocument>.IndexKeys
                    .Ascending("Reservations.MemberId")
                    .Ascending(classSession => classSession.StartTime),
                new CreateIndexOptions { Name = ReservationsMemberIdStartTimeIndexName }),
            new CreateIndexModel<ClassSessionDocument>(
                Builders<ClassSessionDocument>.IndexKeys
                    .Ascending(classSession => classSession.Waitlist)
                    .Ascending(classSession => classSession.StartTime),
                new CreateIndexOptions { Name = WaitlistStartTimeIndexName }),
        ]);
    }
}
