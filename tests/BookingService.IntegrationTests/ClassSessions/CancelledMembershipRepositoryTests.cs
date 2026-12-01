using BookingService.Application;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace BookingService.IntegrationTests.ClassSessions;

/// <summary>The cancelled memberships Booking keeps in MongoDB until their last training day has passed (#913).</summary>
public sealed class CancelledMembershipRepositoryTests
{
    private static readonly DateOnly LastTrainingDay = new(2026, 12, 31);

    [Test]
    public async Task ListEndedAsync_ListsOnlyThoseWhoseLastTrainingDayIsBeforeToday()
    {
        // Arrange: one that ended yesterday, one that ends today, and one later
        using BookingApiFactory factory = Factory();
        var endedYesterday = new CancelledMembership(Guid.NewGuid(), LastTrainingDay);
        await SaveAsync(factory, endedYesterday).ConfigureAwait(false);
        await SaveAsync(factory, new CancelledMembership(Guid.NewGuid(), LastTrainingDay.AddDays(1))).ConfigureAwait(false);
        await SaveAsync(factory, new CancelledMembership(Guid.NewGuid(), LastTrainingDay.AddDays(30))).ConfigureAwait(false);

        // Act
        IReadOnlyList<CancelledMembership> ended = await WithRepository(factory, repository => repository.ListEndedAsync(LastTrainingDay.AddDays(1), CancellationToken.None)).ConfigureAwait(false);

        // Assert
        Assert.That(ended, Is.EqualTo(new[] { endedYesterday }));
    }

    [Test]
    public async Task SaveAsync_TheSameMemberTwice_KeepsOneWithTheLaterDay()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        var memberId = Guid.NewGuid();
        await SaveAsync(factory, new CancelledMembership(memberId, LastTrainingDay)).ConfigureAwait(false);

        // Act
        await SaveAsync(factory, new CancelledMembership(memberId, LastTrainingDay.AddDays(-10))).ConfigureAwait(false);

        // Assert
        IReadOnlyList<CancelledMembership> ended = await WithRepository(factory, repository => repository.ListEndedAsync(LastTrainingDay.AddYears(1), CancellationToken.None)).ConfigureAwait(false);
        Assert.That(ended, Is.EqualTo(new[] { new CancelledMembership(memberId, LastTrainingDay.AddDays(-10)) }));
    }

    [Test]
    public async Task RemoveAsync_ForgetsOnlyThatMember()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        var removed = new CancelledMembership(Guid.NewGuid(), LastTrainingDay);
        var kept = new CancelledMembership(Guid.NewGuid(), LastTrainingDay);
        await SaveAsync(factory, removed).ConfigureAwait(false);
        await SaveAsync(factory, kept).ConfigureAwait(false);

        // Act
        await WithRepository(factory, async repository =>
        {
            await repository.RemoveAsync(removed.MemberId, CancellationToken.None).ConfigureAwait(false);
            return 0;
        }).ConfigureAwait(false);

        // Assert
        IReadOnlyList<CancelledMembership> ended = await WithRepository(factory, repository => repository.ListEndedAsync(LastTrainingDay.AddDays(1), CancellationToken.None)).ConfigureAwait(false);
        Assert.That(ended, Is.EqualTo(new[] { kept }));
    }

    private static Task<int> SaveAsync(BookingApiFactory factory, CancelledMembership cancelledMembership)
    {
        return WithRepository(factory, async repository =>
        {
            await repository.SaveAsync(cancelledMembership, CancellationToken.None).ConfigureAwait(false);
            return 0;
        });
    }

    private static async Task<T> WithRepository<T>(BookingApiFactory factory, Func<ICancelledMembershipRepository, Task<T>> use)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        return await use(scope.ServiceProvider.GetRequiredService<ICancelledMembershipRepository>()).ConfigureAwait(false);
    }

    private static BookingApiFactory Factory()
    {
        return new BookingApiFactory(MongoDbContainerSetUp.ConnectionString, $"booking-{Guid.NewGuid():N}", new FakeTimeProvider(new DateTimeOffset(2026, 11, 24, 12, 0, 0, TimeSpan.Zero)));
    }
}
