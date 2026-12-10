namespace BookingService.Repositories;

/// <summary>How a pending event is stored inside its class session (#980). Only the repositories use it.</summary>
internal sealed class PendingEventDocument
{
    public Guid Id { get; init; }

    public string RoutingKey { get; init; } = "";

    /// <summary>The event's JSON, as it is sent.</summary>
    public string Body { get; init; } = "";

    public string? CorrelationId { get; init; }
}
