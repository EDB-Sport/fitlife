using BookingService.Application;
using BookingService.Domain;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using MongoDB.Bson;
using MongoDB.Driver;

namespace BookingService.IntegrationTests.ClassSessions.Repositories;

/// <summary>The <c>classSessions</c> collection has the indexes the member lookup needs, created on the repository's first use (#1192).</summary>
public sealed class ClassSessionIndexTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);

    private static readonly BsonDocument ReservationsIndexKey = new()
    {
        { "Reservations.MemberId", 1 },
        { "StartTime", 1 },
    };

    private static readonly BsonDocument WaitlistIndexKey = new()
    {
        { "Waitlist", 1 },
        { "StartTime", 1 },
    };

    [Test]
    public async Task GetUpcomingForMember_OnFirstUse_CreatesBothMemberLookupIndexes()
    {
        // Arrange: a database nothing has used the repository on yet
        using BookingApiFactory factory = Factory();
        IMongoDatabase database = factory.Services.GetRequiredService<IMongoDatabase>();
        var memberId = Guid.NewGuid();
        using (IServiceScope scope = factory.Services.CreateScope())
        {
            IClassSessionRepository classSessions = scope.ServiceProvider.GetRequiredService<IClassSessionRepository>();

            // Act: the repository's first use
            await classSessions.GetUpcomingForMemberAsync(memberId, Now, CancellationToken.None).ConfigureAwait(false);
        }

        // Assert
        List<BsonDocument> indexes = await IndexesAsync(database).ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(KeyOf(indexes, "reservationsMemberId_startTime"), Is.EqualTo(ReservationsIndexKey));
            Assert.That(KeyOf(indexes, "waitlist_startTime"), Is.EqualTo(WaitlistIndexKey));
        });
    }

    [Test]
    public async Task GetUpcomingForMember_AfterTheCreationFailedOnce_CreatesBothIndexesOnTheNextUse()
    {
        // Arrange: indexes of the same names on other keys make the creation fail once, as MongoDB not answering would
        using BookingApiFactory factory = Factory();
        IMongoDatabase database = factory.Services.GetRequiredService<IMongoDatabase>();
        var memberId = Guid.NewGuid();
        await CreateConflictingAsync(database, "reservationsMemberId_startTime").ConfigureAwait(false);
        await CreateConflictingAsync(database, "waitlist_startTime").ConfigureAwait(false);
        using (IServiceScope scope = factory.Services.CreateScope())
        {
            IClassSessionRepository classSessions = scope.ServiceProvider.GetRequiredService<IClassSessionRepository>();
            await Assert.ThatAsync(() => classSessions.GetUpcomingForMemberAsync(memberId, Now, CancellationToken.None), Throws.Exception)
                .ConfigureAwait(false);
        }

        await database.GetCollection<BsonDocument>("classSessions").Indexes.DropOneAsync("reservationsMemberId_startTime").ConfigureAwait(false);
        await database.GetCollection<BsonDocument>("classSessions").Indexes.DropOneAsync("waitlist_startTime").ConfigureAwait(false);

        // Act: the next use, with the obstacles gone
        using (IServiceScope scope = factory.Services.CreateScope())
        {
            IClassSessionRepository classSessions = scope.ServiceProvider.GetRequiredService<IClassSessionRepository>();
            await classSessions.GetUpcomingForMemberAsync(memberId, Now, CancellationToken.None).ConfigureAwait(false);
        }

        // Assert
        List<BsonDocument> indexes = await IndexesAsync(database).ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(KeyOf(indexes, "reservationsMemberId_startTime"), Is.EqualTo(ReservationsIndexKey));
            Assert.That(KeyOf(indexes, "waitlist_startTime"), Is.EqualTo(WaitlistIndexKey));
        });
    }

    private static BookingApiFactory Factory()
    {
        return new BookingApiFactory(MongoDbContainerSetUp.ConnectionString, $"booking-{Guid.NewGuid():N}", new FakeTimeProvider(Now));
    }

    private static async Task CreateConflictingAsync(IMongoDatabase database, string name)
    {
        // A key of its own: MongoDB refuses two indexes with the same key
        await database.GetCollection<BsonDocument>("classSessions").Indexes.CreateOneAsync(new CreateIndexModel<BsonDocument>(
                Builders<BsonDocument>.IndexKeys.Ascending($"Unrelated_{name}"),
                new CreateIndexOptions { Name = name }))
            .ConfigureAwait(false);
    }

    private static async Task<List<BsonDocument>> IndexesAsync(IMongoDatabase database)
    {
        using IAsyncCursor<BsonDocument> cursor = await database.GetCollection<BsonDocument>("classSessions").Indexes.ListAsync().ConfigureAwait(false);
        return await cursor.ToListAsync().ConfigureAwait(false);
    }

    private static BsonDocument KeyOf(List<BsonDocument> indexes, string name)
    {
        BsonDocument? index = indexes.Find(candidate => candidate["name"] == name);
        return index?["key"].AsBsonDocument
            ?? throw new AssertionException(
                $"The classSessions collection has no index named {name}: {string.Join(", ", indexes.ConvertAll(stored => stored["name"].AsString))}.");
    }
}
