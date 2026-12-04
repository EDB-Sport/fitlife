using MembershipService.Application;
using MembershipService.Domain;
using Moq;

namespace MembershipService.Tests;

/// <summary>
/// The events a handler saved with its memberships (#1032), read back as the integration events the job publishes. A save
/// that is refused keeps nothing, as in MongoDB.
/// </summary>
public sealed class SavedEvents
{
    private readonly List<PendingEvent> _pending = [];

    /// <summary>The saved events as they are stored, in order.</summary>
    public IReadOnlyList<PendingEvent> Pending => _pending;

    /// <summary>The saved events as the integration events they are, in order.</summary>
    public IReadOnlyList<object> Events => [.. _pending.Select(MembershipEvents.Read)];

    /// <summary>Keeps the events of a save that was stored.</summary>
    /// <param name="pendingEvents">The events.</param>
    public void Add(IEnumerable<PendingEvent> pendingEvents)
    {
        _pending.AddRange(pendingEvents);
    }

    /// <summary>Makes every save of a membership with its events succeed, and keeps the events.</summary>
    /// <param name="memberships">The repository the handler saves to.</param>
    public void Record(Mock<IMembershipRepository> memberships)
    {
        ArgumentNullException.ThrowIfNull(memberships);
        memberships.Setup(repository => repository.SaveAsync(It.IsAny<Membership>(), It.IsAny<IReadOnlyList<PendingEvent>>(), It.IsAny<CancellationToken>()))
            .Callback<Membership, IReadOnlyList<PendingEvent>, CancellationToken>((_, pendingEvents, _) => Add(pendingEvents))
            .Returns(Task.CompletedTask);
    }

    /// <summary>Checks that no membership was saved, with events or without.</summary>
    /// <param name="memberships">The repository the handler saves to.</param>
    public static void VerifyNothingSaved(Mock<IMembershipRepository> memberships)
    {
        ArgumentNullException.ThrowIfNull(memberships);
        memberships.Verify(repository => repository.SaveAsync(It.IsAny<Membership>(), It.IsAny<CancellationToken>()), Times.Never);
        memberships.Verify(repository => repository.SaveAsync(It.IsAny<Membership>(), It.IsAny<IReadOnlyList<PendingEvent>>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
