using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Serializers;
using MongoDB.Driver;
using NotificationService.Models;

namespace NotificationService.Repositories;

/// <summary>Notifications in the <c>notifications</c> collection, keyed by their id, so a second insert is refused.</summary>
/// <param name="database">The service's database.</param>
public sealed class MongoNotificationRepository(IMongoDatabase database) : INotificationRepository
{
    /// <summary>The delivery log's index: a member's notifications, newest first (#1192).</summary>
    private const string MemberOccurredAtIndexName = "memberId_occurredAt";

    private readonly IMongoCollection<Notification> _notifications = Collection(database);
    private readonly Lock _indexLock = new();
    private Task? _index;

    /// <inheritdoc />
    public async Task<bool> TryAddAsync(Notification notification, CancellationToken cancellationToken)
    {
        await MemberOccurredAtIndexAsync().ConfigureAwait(false);
        try
        {
            await _notifications.InsertOneAsync(notification, options: null, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (MongoWriteException exception) when (exception.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            return false;
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Notification>> ListForMemberAsync(string memberId, CancellationToken cancellationToken)
    {
        await MemberOccurredAtIndexAsync().ConfigureAwait(false);
        return await _notifications.Find(notification => notification.MemberId == memberId)
            .SortByDescending(notification => notification.OccurredAt)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Creates the delivery log's index once per process, as the unique account-id index on <c>members</c> (#170). A
    /// creation that failed (MongoDB not answering yet) is tried again on the next use, instead of failing until the
    /// service restarts, and a database that already has the index keeps it.
    /// </summary>
    private Task MemberOccurredAtIndexAsync()
    {
        lock (_indexLock)
        {
            if (_index is null || _index.IsFaulted || _index.IsCanceled)
            {
                _index = _notifications.Indexes.CreateOneAsync(new CreateIndexModel<Notification>(
                    Builders<Notification>.IndexKeys
                        .Ascending(notification => notification.MemberId)
                        .Descending(notification => notification.OccurredAt),
                    new CreateIndexOptions { Name = MemberOccurredAtIndexName }));
            }

            return _index;
        }
    }

    private static IMongoCollection<Notification> Collection(IMongoDatabase database)
    {
        // The time as a BSON date (UTC), so MongoDB sorts by it; the driver's default for DateTimeOffset is an array
        BsonClassMap.TryRegisterClassMap<Notification>(map =>
        {
            map.AutoMap();
            map.MapMember(notification => notification.OccurredAt).SetSerializer(new DateTimeOffsetSerializer(BsonType.DateTime));
            // Only a trainer's own Notifikation has a sender (#1118): the others are stored, and read, without the field
            map.MapMember(notification => notification.SentBy).SetDefaultValue((string?)null).SetIgnoreIfNull(true);
        });
        return database.GetCollection<Notification>("notifications");
    }
}
