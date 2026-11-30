using MemberPortal.Web.DevTools;

namespace MemberPortal.Web.Tests;

/// <summary>Answers with the queues the test sets, without asking RabbitMQ. Null is RabbitMQ unavailable.</summary>
internal sealed class FakeQueueStatusReader : IQueueStatusReader
{
    public IReadOnlyList<QueueStatus>? Queues { get; set; } = [];

    public Task<IReadOnlyList<QueueStatus>?> ReadAllAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult(Queues);
    }
}
