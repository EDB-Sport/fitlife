using MembershipService.Application;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace MembershipService.Repositories;

/// <summary>How a pending event is stored inside its membership (#1032). Only the repositories use it.</summary>
internal sealed class PendingEventDocument
{
    [BsonGuidRepresentation(GuidRepresentation.Standard)]
    public Guid Id { get; init; }

    public string RoutingKey { get; init; } = "";

    /// <summary>The event's JSON, as it is sent.</summary>
    public string Body { get; init; } = "";

    public string? CorrelationId { get; init; }

    /// <summary>A pending event as it is stored.</summary>
    /// <param name="pendingEvent">The pending event.</param>
    /// <returns>Its document.</returns>
    public static PendingEventDocument From(PendingEvent pendingEvent)
    {
        return new PendingEventDocument
        {
            Id = pendingEvent.Id,
            RoutingKey = pendingEvent.RoutingKey,
            Body = pendingEvent.Body,
            CorrelationId = pendingEvent.CorrelationId,
        };
    }

    /// <summary>The pending event this document stores.</summary>
    /// <returns>The pending event.</returns>
    public PendingEvent ToPendingEvent()
    {
        return new PendingEvent(Id, RoutingKey, Body, CorrelationId);
    }
}
