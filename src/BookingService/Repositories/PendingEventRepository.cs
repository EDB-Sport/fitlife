using BookingService.Application;
using MongoDB.Driver;

namespace BookingService.Repositories;

/// <summary>
/// The pending events inside the <c>classSessions</c> documents (#980). <see cref="ClassSessionRepository"/> appends them in
/// the save of the change; this class lists them for the job and removes each one RabbitMQ has taken, without touching the
/// class session's version.
/// </summary>
public sealed class PendingEventRepository : IPendingEventRepository
{
    private readonly IMongoCollection<ClassSessionDocument> _collection;

    /// <summary>Creates the repository on the service's own database.</summary>
    /// <param name="database">The Booking database.</param>
    public PendingEventRepository(IMongoDatabase database)
    {
        _collection = database.GetCollection<ClassSessionDocument>("classSessions");
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<PendingEvent>> ListAsync(CancellationToken cancellationToken)
    {
        List<List<PendingEventDocument>> perClassSession = await _collection
            .Find(Builders<ClassSessionDocument>.Filter.SizeGt(document => document.PendingEvents, 0))
            .Project(document => document.PendingEvents)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return [.. perClassSession.SelectMany(pendingEvents => pendingEvents).Select(Read)];
    }

    /// <inheritdoc />
    public Task RemoveAsync(Guid pendingEventId, CancellationToken cancellationToken)
    {
        return _collection.UpdateOneAsync(
            Builders<ClassSessionDocument>.Filter.ElemMatch(document => document.PendingEvents, pendingEvent => pendingEvent.Id == pendingEventId),
            Builders<ClassSessionDocument>.Update.PullFilter(document => document.PendingEvents, pendingEvent => pendingEvent.Id == pendingEventId),
            cancellationToken: cancellationToken);
    }

    /// <summary>A pending event as it is stored.</summary>
    /// <param name="pendingEvent">The pending event.</param>
    /// <returns>Its document.</returns>
    internal static PendingEventDocument Write(PendingEvent pendingEvent)
    {
        return new PendingEventDocument
        {
            Id = pendingEvent.Id,
            RoutingKey = pendingEvent.RoutingKey,
            Body = pendingEvent.Body,
            CorrelationId = pendingEvent.CorrelationId,
        };
    }

    private static PendingEvent Read(PendingEventDocument document)
    {
        return new PendingEvent(document.Id, document.RoutingKey, document.Body, document.CorrelationId);
    }
}
