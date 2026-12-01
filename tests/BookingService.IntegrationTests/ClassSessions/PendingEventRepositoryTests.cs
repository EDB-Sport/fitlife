using BookingService.Application;
using BookingService.Domain;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using ReservationMadeEvent = FitLife.Messaging.Events.ReservationMade;

namespace BookingService.IntegrationTests.ClassSessions;

/// <summary>
/// The events of a change are saved in the class session's own document, in the same write (#980): stored together with the
/// change or not at all, and removed one by one once published.
/// </summary>
public sealed class PendingEventRepositoryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task List_AfterASaveWithEvents_ReturnsThemInTheOrderTheyWereSaved()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        ClassSession classSession = await StoredAsync(factory).ConfigureAwait(false);
        PendingEvent first = Pending("first");
        PendingEvent second = Pending("second");
        using IServiceScope scope = factory.Services.CreateScope();
        await ClassSessions(scope).SaveAsync(classSession, [first, second], CancellationToken.None).ConfigureAwait(false);

        // Act
        IReadOnlyList<PendingEvent> listed = await PendingEvents(scope).ListAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(listed, Is.EqualTo(new[] { first, second }));
    }

    [Test]
    public async Task List_AfterARefusedSave_HasNoneOfItsEvents()
    {
        // Arrange: another request saved the class session since this copy was read (#245)
        using BookingApiFactory factory = Factory();
        ClassSession classSession = await StoredAsync(factory).ConfigureAwait(false);
        using IServiceScope scope = factory.Services.CreateScope();
        ClassSession stale = await ReadAsync(scope, classSession.Id).ConfigureAwait(false);
        await ClassSessions(scope).SaveAsync(await ReadAsync(scope, classSession.Id).ConfigureAwait(false), CancellationToken.None).ConfigureAwait(false);
        Assert.ThrowsAsync<ConcurrencyConflictException>(() => ClassSessions(scope).SaveAsync(stale, [Pending("lost")], CancellationToken.None));

        // Act
        IReadOnlyList<PendingEvent> listed = await PendingEvents(scope).ListAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(listed, Is.Empty);
    }

    [Test]
    public async Task Remove_TakesOnlyThatEvent()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        ClassSession classSession = await StoredAsync(factory).ConfigureAwait(false);
        PendingEvent first = Pending("first");
        PendingEvent second = Pending("second");
        using IServiceScope scope = factory.Services.CreateScope();
        await ClassSessions(scope).SaveAsync(classSession, [first, second], CancellationToken.None).ConfigureAwait(false);

        // Act
        await PendingEvents(scope).RemoveAsync(first.Id, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(await PendingEvents(scope).ListAsync(CancellationToken.None).ConfigureAwait(false), Is.EqualTo(new[] { second }));
    }

    [Test]
    public async Task Save_AfterTheJobRemovedAnEvent_KeepsTheRemovalAndAddsItsOwn()
    {
        // Arrange: a request read the class session while the first event was pending, then the job published it
        using BookingApiFactory factory = Factory();
        ClassSession classSession = await StoredAsync(factory).ConfigureAwait(false);
        PendingEvent published = Pending("published");
        PendingEvent next = Pending("next");
        using IServiceScope scope = factory.Services.CreateScope();
        await ClassSessions(scope).SaveAsync(classSession, [published], CancellationToken.None).ConfigureAwait(false);
        ClassSession readByARequest = await ReadAsync(scope, classSession.Id).ConfigureAwait(false);
        await PendingEvents(scope).RemoveAsync(published.Id, CancellationToken.None).ConfigureAwait(false);

        // Act: the job's removal doesn't make the request's save stale, nor does the save bring the event back
        await ClassSessions(scope).SaveAsync(readByARequest, [next], CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(await PendingEvents(scope).ListAsync(CancellationToken.None).ConfigureAwait(false), Is.EqualTo(new[] { next }));
    }

    [Test]
    public async Task Save_WithoutEvents_KeepsTheEventsStillPending()
    {
        // Arrange: the waitlist-closing job saves a class session whose event RabbitMQ hasn't taken yet
        using BookingApiFactory factory = Factory();
        ClassSession classSession = await StoredAsync(factory).ConfigureAwait(false);
        PendingEvent pending = Pending("pending");
        using IServiceScope scope = factory.Services.CreateScope();
        await ClassSessions(scope).SaveAsync(classSession, [pending], CancellationToken.None).ConfigureAwait(false);

        // Act
        await ClassSessions(scope).SaveAsync(await ReadAsync(scope, classSession.Id).ConfigureAwait(false), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(await PendingEvents(scope).ListAsync(CancellationToken.None).ConfigureAwait(false), Is.EqualTo(new[] { pending }));
    }

    private static PendingEvent Pending(string reservationId)
    {
        return PendingEvent.For(new ReservationMadeEvent(reservationId, "the-class-session", "the-member", Now.AddDays(1)));
    }

    private static IClassSessionRepository ClassSessions(IServiceScope scope)
    {
        return scope.ServiceProvider.GetRequiredService<IClassSessionRepository>();
    }

    private static IPendingEventRepository PendingEvents(IServiceScope scope)
    {
        return scope.ServiceProvider.GetRequiredService<IPendingEventRepository>();
    }

    private static async Task<ClassSession> ReadAsync(IServiceScope scope, Guid classSessionId)
    {
        return await ClassSessions(scope).GetByIdAsync(classSessionId, CancellationToken.None).ConfigureAwait(false)
            ?? throw new InvalidOperationException("The class session wasn't stored.");
    }

    private static async Task<ClassSession> StoredAsync(BookingApiFactory factory)
    {
        var classSession = new ClassSession(
            Guid.NewGuid(), new Capacity(2), Now.AddDays(1), new ClassSessionDetails(Guid.NewGuid(), Guid.NewGuid(), new Instructor("Mette"), TimeSpan.FromMinutes(60)));
        await factory.AddAsync(classSession).ConfigureAwait(false);
        return classSession;
    }

    private static BookingApiFactory Factory()
    {
        return new BookingApiFactory(MongoDbContainerSetUp.ConnectionString, $"booking-{Guid.NewGuid():N}", new FakeTimeProvider(Now));
    }
}
