namespace MemberPortal.Web.DevTools;

/// <summary>What one RabbitMQ queue holds, as the status page shows it (#715).</summary>
/// <param name="Name">The queue's name.</param>
/// <param name="Messages">How many messages are in the queue, ready and unacknowledged.</param>
/// <param name="Consumers">How many consumers read the queue.</param>
public sealed record QueueStatus(string Name, int Messages, int Consumers);
