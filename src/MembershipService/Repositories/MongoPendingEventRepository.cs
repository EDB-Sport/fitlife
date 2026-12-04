using MembershipService.Application;
using MongoDB.Driver;
using static MembershipService.Repositories.MongoMembershipRepository;

namespace MembershipService.Repositories;

/// <summary>
/// The pending events inside the <c>memberships</c> documents (#1032). <see cref="MongoMembershipRepository"/> appends them in
/// the save of the change; this class lists them for the job and removes each one RabbitMQ has taken, without touching the
/// membership's version.
/// </summary>
/// <param name="database">The service's database.</param>
public sealed class MongoPendingEventRepository(IMongoDatabase database) : IPendingEventRepository
{
    private readonly IMongoCollection<MembershipDocument> _memberships = database.GetCollection<MembershipDocument>("memberships");

    /// <inheritdoc />
    public async Task<IReadOnlyList<PendingEvent>> ListAsync(CancellationToken cancellationToken)
    {
        List<List<PendingEventDocument>> perMembership = await _memberships
            .Find(Builders<MembershipDocument>.Filter.SizeGt(document => document.PendingEvents, 0))
            .Project(document => document.PendingEvents)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return [.. perMembership.SelectMany(pendingEvents => pendingEvents).Select(document => document.ToPendingEvent())];
    }

    /// <inheritdoc />
    public Task RemoveAsync(Guid pendingEventId, CancellationToken cancellationToken)
    {
        return _memberships.UpdateOneAsync(
            Builders<MembershipDocument>.Filter.ElemMatch(document => document.PendingEvents, pendingEvent => pendingEvent.Id == pendingEventId),
            Builders<MembershipDocument>.Update.PullFilter(document => document.PendingEvents, pendingEvent => pendingEvent.Id == pendingEventId),
            cancellationToken: cancellationToken);
    }
}
