using MembershipService.Domain;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Driver;

namespace MembershipService.IntegrationTests.Repositories;

/// <summary>The <c>memberships</c> collection has the member-id index its lookups by member need (#1192).</summary>
public sealed class MembershipIndexTests
{
    /// <summary>The index's name in the collection.</summary>
    private const string IndexName = "memberId";

    private readonly MongoDbFixture _mongo = new();
    private readonly MembershipFactory _factory;

    public MembershipIndexTests()
    {
        _factory = new MembershipFactory(_mongo);
    }

    [OneTimeSetUp]
    public async Task StartMongoDb()
    {
        await _mongo.StartAsync().ConfigureAwait(false);
    }

    [OneTimeTearDown]
    public async Task Stop()
    {
        await _factory.DisposeAsync().ConfigureAwait(false);
        await _mongo.DisposeAsync().ConfigureAwait(false);
    }

    [Test]
    public async Task FindByMemberId_OnFirstUse_CreatesTheMemberIdIndex()
    {
        // Arrange: a database nothing has used the repository on yet
        IMongoDatabase database = _factory.Services.GetRequiredService<IMongoDatabase>();
        IMembershipRepository memberships = _factory.Services.GetRequiredService<IMembershipRepository>();

        // Act: the repository's first use
        await memberships.FindByMemberIdAsync(Guid.NewGuid(), CancellationToken.None).ConfigureAwait(false);

        // Assert
        BsonDocument index = await IndexAsync(database).ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(index["key"], Is.EqualTo(new BsonDocument("MemberId", 1)));
            Assert.That(index.GetValue("unique", false).ToBoolean(), Is.False);
        });
    }

    [Test]
    public async Task FindByMemberId_AfterTheCreationFailedOnce_CreatesTheIndexOnTheNextUse()
    {
        // Arrange: an index of the same name on another key makes the creation fail once, as MongoDB not answering would
        var mongo = new MongoDbFixture();
        await mongo.StartAsync().ConfigureAwait(false);
        var factory = new MembershipFactory(mongo);
        try
        {
            IMongoDatabase database = factory.Services.GetRequiredService<IMongoDatabase>();
            IMembershipRepository memberships = factory.Services.GetRequiredService<IMembershipRepository>();
            await database.GetCollection<BsonDocument>("memberships").Indexes.CreateOneAsync(new CreateIndexModel<BsonDocument>(
                    Builders<BsonDocument>.IndexKeys.Ascending("Unrelated"),
                    new CreateIndexOptions { Name = IndexName }))
                .ConfigureAwait(false);
            await Assert.ThatAsync(() => memberships.FindByMemberIdAsync(Guid.NewGuid(), CancellationToken.None), Throws.Exception)
                .ConfigureAwait(false);
            await database.GetCollection<BsonDocument>("memberships").Indexes.DropOneAsync(IndexName).ConfigureAwait(false);

            // Act: the next use, with the obstacle gone
            await memberships.FindByMemberIdAsync(Guid.NewGuid(), CancellationToken.None).ConfigureAwait(false);

            // Assert
            BsonDocument index = await IndexAsync(database).ConfigureAwait(false);
            Assert.That(index["key"], Is.EqualTo(new BsonDocument("MemberId", 1)));
        }
        finally
        {
            await factory.DisposeAsync().ConfigureAwait(false);
            await mongo.DisposeAsync().ConfigureAwait(false);
        }
    }

    private static async Task<BsonDocument> IndexAsync(IMongoDatabase database)
    {
        using IAsyncCursor<BsonDocument> cursor = await database.GetCollection<BsonDocument>("memberships").Indexes.ListAsync().ConfigureAwait(false);
        List<BsonDocument> indexes = await cursor.ToListAsync().ConfigureAwait(false);
        BsonDocument? index = indexes.Find(candidate => candidate["name"] == IndexName);
        return index
            ?? throw new AssertionException(
                $"The memberships collection has no index named {IndexName}: {string.Join(", ", indexes.ConvertAll(stored => stored["name"].AsString))}.");
    }
}
