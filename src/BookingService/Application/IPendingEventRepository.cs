namespace BookingService.Application;

/// <summary>
/// The events saved with the class sessions and not yet published (#980). They are written by
/// <see cref="IClassSessionRepository.SaveAsync(Domain.ClassSession, IReadOnlyList{PendingEvent}, CancellationToken)"/>, in the
/// same write as the change; the MongoDB class is <c>Repositories/PendingEventRepository</c>.
/// </summary>
public interface IPendingEventRepository
{
    /// <summary>Every pending event, those of one class session in the order they were saved.</summary>
    /// <param name="cancellationToken">Stops the query.</param>
    Task<IReadOnlyList<PendingEvent>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Removes a pending event once RabbitMQ has taken it. The class session's version stays, so no request's save is refused for it.</summary>
    /// <param name="pendingEventId">The pending event's id.</param>
    /// <param name="cancellationToken">Stops the write.</param>
    Task RemoveAsync(Guid pendingEventId, CancellationToken cancellationToken);
}
