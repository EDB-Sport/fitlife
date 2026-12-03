using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Driver;
using NotificationService.Repositories;

namespace NotificationService.IntegrationTests.Repositories;

/// <summary>A member's notifications are listed through an index that matches the newest-first sort (#1192).</summary>
public sealed class NotificationIndexTests
{
    [Test]
    public async Task ListForMember_TheFirstTime_CreatesTheMemberIndexNewestFirst()
    {
        // Arrange
        await using var factory = new NotificationServiceFactory();
        INotificationRepository notifications = factory.Services.GetRequiredService<INotificationRepository>();

        // Act
        await notifications.ListForMemberAsync("member-" + Guid.NewGuid().ToString("N"), CancellationToken.None).ConfigureAwait(false);

        // Assert
        IMongoDatabase database = factory.Services.GetRequiredService<IMongoDatabase>();
        using IAsyncCursor<BsonDocument> cursor = await database.GetCollection<BsonDocument>("notifications").Indexes.ListAsync().ConfigureAwait(false);
        List<BsonDocument> indexes = await cursor.ToListAsync().ConfigureAwait(false);
        BsonDocument? index = indexes.Find(candidate => string.Equals(candidate["name"].AsString, "memberId_occurredAt", StringComparison.Ordinal));
        Assert.That(index?["key"], Is.EqualTo(new BsonDocument { { "MemberId", 1 }, { "OccurredAt", -1 } }));
    }
}
