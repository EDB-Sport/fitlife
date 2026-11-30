namespace MemberPortal.Web.DevTools;

/// <summary>Reads RabbitMQ's queues for the local status page (#715).</summary>
public interface IQueueStatusReader
{
    /// <summary>Reads every queue's counts. Null when RabbitMQ can't be asked; it is not an exception.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>One status per queue, or null when RabbitMQ is not available.</returns>
    Task<IReadOnlyList<QueueStatus>?> ReadAllAsync(CancellationToken cancellationToken);
}
