using BookingService.Application;
using BookingService.Domain;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace BookingService.IntegrationTests.ClassSessions;

/// <summary>The class sessions a member has a reservation or a waitlist entry on, that start after now (#265).</summary>
public sealed class UpcomingForMemberRepositoryTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task GetUpcomingForMemberAsync_WithAReservationAndAWaitlistEntry_ReturnsBothClassSessions()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        var memberId = Guid.NewGuid();
        ClassSession reserved = At(Now.AddDays(1));
        reserved.Reserve(memberId, factory.Clock);
        ClassSession waiting = At(Now.AddDays(2));
        waiting.Reserve(Guid.NewGuid(), factory.Clock);
        waiting.JoinWaitlist(memberId, factory.Clock);
        await factory.AddAsync(reserved).ConfigureAwait(false);
        await factory.AddAsync(waiting).ConfigureAwait(false);

        // Act
        IReadOnlyList<ClassSession> upcoming = await UpcomingAsync(factory, memberId, Now).ConfigureAwait(false);

        // Assert
        Assert.That(upcoming.Select(classSession => classSession.Id), Is.EquivalentTo(new[] { reserved.Id, waiting.Id }));
    }

    [Test]
    public async Task GetUpcomingForMemberAsync_LeavesOutPastClassSessionsAndOtherMembers()
    {
        // Arrange: the member's class session that has started, and another member's upcoming one
        using BookingApiFactory factory = Factory();
        var memberId = Guid.NewGuid();
        ClassSession started = At(Now.AddHours(1));
        started.Reserve(memberId, factory.Clock);
        ClassSession someoneElses = At(Now.AddDays(1));
        someoneElses.Reserve(Guid.NewGuid(), factory.Clock);
        await factory.AddAsync(started).ConfigureAwait(false);
        await factory.AddAsync(someoneElses).ConfigureAwait(false);

        // Act: two hours later
        IReadOnlyList<ClassSession> upcoming = await UpcomingAsync(factory, memberId, Now.AddHours(2)).ConfigureAwait(false);

        // Assert
        Assert.That(upcoming, Is.Empty);
    }

    [Test]
    public async Task GetUpcomingForMemberAsync_AtTheStart_LeavesItOut()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        var memberId = Guid.NewGuid();
        ClassSession classSession = At(Now.AddHours(1));
        classSession.Reserve(memberId, factory.Clock);
        await factory.AddAsync(classSession).ConfigureAwait(false);

        // Act: now is the start, which is not after now
        IReadOnlyList<ClassSession> upcoming = await UpcomingAsync(factory, memberId, Now.AddHours(1)).ConfigureAwait(false);

        // Assert
        Assert.That(upcoming, Is.Empty);
    }

    [Test]
    public async Task GetUpcomingForMemberAsync_ASecondBeforeTheStart_KeepsIt()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        var memberId = Guid.NewGuid();
        ClassSession classSession = At(Now.AddHours(1));
        classSession.Reserve(memberId, factory.Clock);
        await factory.AddAsync(classSession).ConfigureAwait(false);

        // Act
        IReadOnlyList<ClassSession> upcoming = await UpcomingAsync(factory, memberId, Now.AddHours(1).AddSeconds(-1)).ConfigureAwait(false);

        // Assert
        Assert.That(upcoming.Select(stored => stored.Id), Is.EqualTo(new[] { classSession.Id }));
    }

    private static ClassSession At(DateTimeOffset start)
    {
        return new ClassSession(Guid.NewGuid(), new Capacity(1), start, new ClassSessionDetails(Guid.NewGuid(), Guid.NewGuid(), new Instructor("Mette"), TimeSpan.FromMinutes(60)));
    }

    private static async Task<IReadOnlyList<ClassSession>> UpcomingAsync(BookingApiFactory factory, Guid memberId, DateTimeOffset now)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        IClassSessionRepository repository = scope.ServiceProvider.GetRequiredService<IClassSessionRepository>();
        return await repository.GetUpcomingForMemberAsync(memberId, now, CancellationToken.None).ConfigureAwait(false);
    }

    private static BookingApiFactory Factory()
    {
        return new BookingApiFactory(MongoDbContainerSetUp.ConnectionString, $"booking-{Guid.NewGuid():N}", new FakeTimeProvider(Now));
    }
}
