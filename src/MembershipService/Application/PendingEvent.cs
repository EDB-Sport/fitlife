namespace MembershipService.Application;

/// <summary>
/// An integration event saved with its membership, in the same save as the change, until RabbitMQ has taken it (#1032, the
/// transactional outbox pattern, as Booking's since #980). <c>Application/MembershipEvents</c> makes one from an event;
/// <c>Jobs/PendingEventsJob</c> publishes it and then removes it.
/// </summary>
/// <param name="Id">Fixed when the event is saved, and sent as the message's <c>MessageId</c>: a repeated publish keeps it.</param>
/// <param name="RoutingKey">The event's routing key, e.g. <c>membership-paused</c>.</param>
/// <param name="Body">The event as the JSON it is sent as.</param>
/// <param name="CorrelationId">The correlation ID of the request that saved it, so the message carries it on (#19); null without one.</param>
public sealed record PendingEvent(Guid Id, string RoutingKey, string Body, string? CorrelationId);
