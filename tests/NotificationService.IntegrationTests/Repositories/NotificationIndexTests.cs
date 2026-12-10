using MongoDB.Bson;
using MongoDB.Driver;
using NotificationService.Repositories;

namespace NotificationService.IntegrationTests.Repositories;

/// <summary>The <c>notifications</c> collection has the index the delivery log's lookup and sort need (#1192).</summary>
public sealed class NotificationIndexTests
{
    /// <summary>The index's name in the collection.</summary>
    private const string IndexName = "memberId_occurredAt";

    private static readonly BsonDocument IndexKey = new()
    {
        { "MemberId", 1 },
        { "OccurredAt", -1 },
    };

    [Test]
    public async Task ListForMember_OnFirstUse_CreatesTheMemberOccurredAtIndex()
    {
        // Arrange: a database of its own, where nothing has used the repository yet
        using var client = new MongoClient(TestInfrastructure.MongoDb.GetConnectionString());
        IMongoDatabase database = client.GetDatabase($"notification-{Guid.NewGuid():N}");
        var notifications = new MongoNotificationRepository(database);

        // Act: the repository's first use
        await notifications.ListForMemberAsync("member-1", CancellationToken.None).ConfigureAwait(false);

        // Assert
        BsonDocument index = await IndexAsync(database).ConfigureAwait(false);
        Assert.That(index["key"], Is.EqualTo(IndexKey));
    }

    [Test]
    public async Task ListForMember_AfterTheCreationFailedOnce_CreatesTheIndexOnTheNextUse()
    {
        // Arrange: an index of the same name on another key makes the creation fail once, as MongoDB not answering would
        using var client = new MongoClient(TestInfrastructure.MongoDb.GetConnectionString());
        IMongoDatabase database = client.GetDatabase($"notification-{Guid.NewGuid():N}");
        var notifications = new MongoNotificationRepository(database);
        await database.GetCollection<BsonDocument>("notifications").Indexes.CreateOneAsync(new CreateIndexModel<BsonDocument>(
                Builders<BsonDocument>.IndexKeys.Ascending("Unrelated"),
                new CreateIndexOptions { Name = IndexName }))
            .ConfigureAwait(false);
        await Assert.ThatAsync(() => notifications.ListForMemberAsync("member-1", CancellationToken.None), Throws.Exception)
            .ConfigureAwait(false);
        await database.GetCollection<BsonDocument>("notifications").Indexes.DropOneAsync(IndexName).ConfigureAwait(false);

        // Act: the next use, with the obstacle gone
        await notifications.ListForMemberAsync("member-1", CancellationToken.None).ConfigureAwait(false);

        // Assert
        BsonDocument index = await IndexAsync(database).ConfigureAwait(false);
        Assert.That(index["key"], Is.EqualTo(IndexKey));
    }

    private static async Task<BsonDocument> IndexAsync(IMongoDatabase database)
    {
        using IAsyncCursor<BsonDocument> cursor = await database.GetCollection<BsonDocument>("notifications").Indexes.ListAsync().ConfigureAwait(false);
        List<BsonDocument> indexes = await cursor.ToListAsync().ConfigureAwait(false);
        BsonDocument? index = indexes.Find(candidate => candidate["name"] == IndexName);
        return index
            ?? throw new AssertionException(
                $"The notifications collection has no index named {IndexName}: {string.Join(", ", indexes.ConvertAll(stored => stored["name"].AsString))}.");
    }
}
