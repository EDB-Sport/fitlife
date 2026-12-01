using BookingService.Application;
using BookingService.Domain;
using Moq;

namespace BookingService.Tests.Application;

/// <summary>
/// The events a handler saved with its class sessions (#980), read back as the integration events the job publishes. A save
/// that is refused keeps nothing, as in MongoDB.
/// </summary>
public sealed class SavedEvents
{
    private readonly List<PendingEvent> _pending = [];

    /// <summary>The saved events as they are stored, in order.</summary>
    public IReadOnlyList<PendingEvent> Pending => _pending;

    /// <summary>The saved events as the integration events they are, in order.</summary>
    public IReadOnlyList<object> Events => [.. _pending.Select(BookingEvents.Read)];

    /// <summary>Makes every save of a class session with its events succeed, and keeps the events.</summary>
    /// <param name="classSessions">The repository the handler saves to.</param>
    public void Record(Mock<IClassSessionRepository> classSessions)
    {
        ArgumentNullException.ThrowIfNull(classSessions);
        classSessions.Setup(repository => repository.SaveAsync(It.IsAny<ClassSession>(), It.IsAny<IReadOnlyList<PendingEvent>>(), It.IsAny<CancellationToken>()))
            .Callback<ClassSession, IReadOnlyList<PendingEvent>, CancellationToken>((_, pendingEvents, _) => _pending.AddRange(pendingEvents))
            .Returns(Task.CompletedTask);
    }
}
