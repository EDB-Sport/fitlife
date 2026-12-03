using BookingService.Application;
using BookingService.Domain;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using MongoDB.Bson;
using MongoDB.Driver;

namespace BookingService.IntegrationTests.ClassSessions.Repositories;

/// <summary>
/// A member's upcoming class sessions are read through an index, not by reading every class session ever scheduled (#1192):
/// <c>GET /reservations/mine</c> and every MembershipPaused, MembershipCancelled end and PaymentDeadlinePassed use it.
/// </summary>
public sealed class ClassSessionIndexTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);
    private static readonly string[] MemberIndexes = ["reservations_memberId_startTime", "waitlist_startTime"];

    [Test]
    public async Task GetUpcomingForMember_TheFirstTime_CreatesTheMemberIndexes()
    {
        // Arrange
        using var factory = new BookingApiFactory(MongoDbContainerSetUp.ConnectionString, $"booking-{Guid.NewGuid():N}", new FakeTimeProvider(Now));
        await factory.AddAsync(ClassSessionWith(Guid.NewGuid())).ConfigureAwait(false);
        using IServiceScope scope = factory.Services.CreateScope();
        IClassSessionRepository repository = scope.ServiceProvider.GetRequiredService<IClassSessionRepository>();

        // Act
        await repository.GetUpcomingForMemberAsync(Guid.NewGuid(), Now, CancellationToken.None).ConfigureAwait(false);

        // Assert
        IReadOnlyList<string> names = await IndexNamesAsync(factory.Services.GetRequiredService<IMongoDatabase>()).ConfigureAwait(false);
        Assert.That(names, Is.SupersetOf(MemberIndexes));
    }

    [Test]
    public async Task GetUpcomingForMember_ReadsThroughTheIndexes()
    {
        // Arrange: the profiler records the repository's own query, so the plan is that of its filter
        using var factory = new BookingApiFactory(MongoDbContainerSetUp.ConnectionString, $"booking-{Guid.NewGuid():N}", new FakeTimeProvider(Now));
        var memberId = Guid.NewGuid();
        await factory.AddAsync(ClassSessionWith(memberId)).ConfigureAwait(false);
        await factory.AddAsync(ClassSessionWith(Guid.NewGuid())).ConfigureAwait(false);
        IMongoDatabase database = factory.Services.GetRequiredService<IMongoDatabase>();
        using IServiceScope scope = factory.Services.CreateScope();
        IClassSessionRepository repository = scope.ServiceProvider.GetRequiredService<IClassSessionRepository>();
        await repository.GetUpcomingForMemberAsync(Guid.NewGuid(), Now, CancellationToken.None).ConfigureAwait(false);
        await database.RunCommandAsync<BsonDocument>(new BsonDocument("profile", 2)).ConfigureAwait(false);

        // Act
        IReadOnlyList<ClassSession> upcoming = await repository.GetUpcomingForMemberAsync(memberId, Now, CancellationToken.None).ConfigureAwait(false);

        // Assert
        await database.RunCommandAsync<BsonDocument>(new BsonDocument("profile", 0)).ConfigureAwait(false);
        BsonDocument find = await database.GetCollection<BsonDocument>("system.profile")
            .Find(new BsonDocument { { "op", "query" }, { "ns", $"{database.DatabaseNamespace.DatabaseName}.classSessions" } })
            .FirstAsync().ConfigureAwait(false);
        string plan = find["planSummary"].AsString;
        Assert.Multiple(() =>
        {
            Assert.That(upcoming, Has.Count.EqualTo(1));
            Assert.That(plan, Does.Contain("IXSCAN").And.Not.Contain("COLLSCAN"));
        });
    }

    private static ClassSession ClassSessionWith(Guid memberId)
    {
        var classSession = new ClassSession(
            Guid.NewGuid(), new Capacity(2), Now.AddDays(1), new ClassSessionDetails(Guid.NewGuid(), Guid.NewGuid(), new Instructor("Mette"), TimeSpan.FromMinutes(60)));
        classSession.Reserve(memberId, new FakeTimeProvider(Now));
        return classSession;
    }

    private static async Task<IReadOnlyList<string>> IndexNamesAsync(IMongoDatabase database)
    {
        using IAsyncCursor<BsonDocument> indexes = await database.GetCollection<BsonDocument>("classSessions").Indexes.ListAsync().ConfigureAwait(false);
        List<BsonDocument> all = await indexes.ToListAsync().ConfigureAwait(false);
        return all.ConvertAll(index => index["name"].AsString);
    }
}
