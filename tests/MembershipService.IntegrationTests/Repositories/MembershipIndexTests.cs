using MembershipService.Domain;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Driver;

namespace MembershipService.IntegrationTests.Repositories;

/// <summary>
/// A member's membership is found through an index on the member id (#1192): every <c>GET /members/me</c> and
/// <c>/by-account</c>, and each member in the hourly runs. Not unique: a member who joins again has two memberships (#1041).
/// </summary>
public sealed class MembershipIndexTests
{
    private readonly MongoDbFixture _mongo;
    private readonly MembershipFactory _factory;

    public MembershipIndexTests()
    {
        _mongo = new MongoDbFixture();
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
    public async Task FindByMemberId_TheFirstTime_CreatesTheMemberIndexNotUnique()
    {
        // Arrange
        IMembershipRepository memberships = _factory.Services.GetRequiredService<IMembershipRepository>();

        // Act
        await memberships.FindByMemberIdAsync(Guid.NewGuid(), CancellationToken.None).ConfigureAwait(false);

        // Assert
        IMongoDatabase database = _factory.Services.GetRequiredService<IMongoDatabase>();
        using IAsyncCursor<BsonDocument> cursor = await database.GetCollection<BsonDocument>("memberships").Indexes.ListAsync().ConfigureAwait(false);
        List<BsonDocument> indexes = await cursor.ToListAsync().ConfigureAwait(false);
        BsonDocument? index = indexes.Find(candidate => string.Equals(candidate["name"].AsString, "memberId", StringComparison.Ordinal));
        Assert.That(
            (index?["key"], index?.GetValue("unique", false).ToBoolean()),
            Is.EqualTo(((BsonValue?)new BsonDocument("MemberId", 1), (bool?)false)));
    }
}
