using MongoDB.Bson;
using MongoDB.Driver;
using TrainingService.Repositories;

namespace TrainingService.IntegrationTests.Repositories;

/// <summary>
/// The <c>consents</c> and <c>healthDataReads</c> collections have the member-lookup indexes their reads need, created on
/// the repository's first use (#1333).
/// </summary>
public sealed class MongoIndexTests
{
    private const string ConsentsCollection = "consents";
    private const string HealthDataReadsCollection = "healthDataReads";

    [Test]
    public async Task ListGivenAsync_OnFirstUse_CreatesTheMemberIdIndexOnConsents()
    {
        // Arrange: a database nothing has used the repository on yet
        IMongoDatabase database = MongoDbFixture.NewDatabase();
        var consents = new MongoConsentRepository(database);

        // Act: the repository's first use
        await consents.ListGivenAsync(Guid.NewGuid(), CancellationToken.None).ConfigureAwait(false);

        // Assert
        BsonDocument index = await IndexAsync(database, ConsentsCollection, "memberId").ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(index["key"], Is.EqualTo(new BsonDocument("MemberId", 1)));
            Assert.That(index.GetValue("unique", false).ToBoolean(), Is.False);
        });
    }

    [Test]
    public async Task ListForMemberAsync_OnFirstUse_CreatesTheMemberIdReadAtIndexOnHealthDataReads()
    {
        // Arrange: a database nothing has used the repository on yet
        IMongoDatabase database = MongoDbFixture.NewDatabase();
        var log = new MongoHealthDataReadLog(database);

        // Act: the repository's first use
        await log.ListForMemberAsync(Guid.NewGuid(), CancellationToken.None).ConfigureAwait(false);

        // Assert
        BsonDocument index = await IndexAsync(database, HealthDataReadsCollection, "memberId_readAt").ConfigureAwait(false);
        Assert.That(index["key"], Is.EqualTo(new BsonDocument { { "MemberId", 1 }, { "ReadAt", -1 } }));
    }

    [Test]
    public async Task ListGivenAsync_AfterTheCreationFailedOnce_CreatesTheIndexOnTheNextUse()
    {
        // Arrange: an index of the same name on another key makes the creation fail once, as MongoDB not answering would
        IMongoDatabase database = MongoDbFixture.NewDatabase();
        var consents = new MongoConsentRepository(database);
        await CreateConflictingAsync(database, ConsentsCollection, "memberId").ConfigureAwait(false);
        await Assert.ThatAsync(() => consents.ListGivenAsync(Guid.NewGuid(), CancellationToken.None), Throws.Exception)
            .ConfigureAwait(false);
        await database.GetCollection<BsonDocument>(ConsentsCollection).Indexes.DropOneAsync("memberId").ConfigureAwait(false);

        // Act: the next use, with the obstacle gone
        await consents.ListGivenAsync(Guid.NewGuid(), CancellationToken.None).ConfigureAwait(false);

        // Assert
        BsonDocument index = await IndexAsync(database, ConsentsCollection, "memberId").ConfigureAwait(false);
        Assert.That(index["key"], Is.EqualTo(new BsonDocument("MemberId", 1)));
    }

    [Test]
    public async Task ListForMemberAsync_AfterTheCreationFailedOnce_CreatesTheIndexOnTheNextUse()
    {
        // Arrange: an index of the same name on another key makes the creation fail once, as MongoDB not answering would
        IMongoDatabase database = MongoDbFixture.NewDatabase();
        var log = new MongoHealthDataReadLog(database);
        await CreateConflictingAsync(database, HealthDataReadsCollection, "memberId_readAt").ConfigureAwait(false);
        await Assert.ThatAsync(() => log.ListForMemberAsync(Guid.NewGuid(), CancellationToken.None), Throws.Exception)
            .ConfigureAwait(false);
        await database.GetCollection<BsonDocument>(HealthDataReadsCollection).Indexes.DropOneAsync("memberId_readAt").ConfigureAwait(false);

        // Act: the next use, with the obstacle gone
        await log.ListForMemberAsync(Guid.NewGuid(), CancellationToken.None).ConfigureAwait(false);

        // Assert
        BsonDocument index = await IndexAsync(database, HealthDataReadsCollection, "memberId_readAt").ConfigureAwait(false);
        Assert.That(index["key"], Is.EqualTo(new BsonDocument { { "MemberId", 1 }, { "ReadAt", -1 } }));
    }

    private static async Task CreateConflictingAsync(IMongoDatabase database, string collection, string name)
    {
        // A key of its own: MongoDB refuses two indexes with the same name on another key
        await database.GetCollection<BsonDocument>(collection).Indexes.CreateOneAsync(new CreateIndexModel<BsonDocument>(
                Builders<BsonDocument>.IndexKeys.Ascending("Unrelated"),
                new CreateIndexOptions { Name = name }))
            .ConfigureAwait(false);
    }

    private static async Task<BsonDocument> IndexAsync(IMongoDatabase database, string collection, string name)
    {
        using IAsyncCursor<BsonDocument> cursor = await database.GetCollection<BsonDocument>(collection).Indexes.ListAsync().ConfigureAwait(false);
        List<BsonDocument> indexes = await cursor.ToListAsync().ConfigureAwait(false);
        BsonDocument? index = indexes.Find(candidate => candidate["name"] == name);
        return index
            ?? throw new AssertionException(
                $"The {collection} collection has no index named {name}: {string.Join(", ", indexes.ConvertAll(stored => stored["name"].AsString))}.");
    }
}
