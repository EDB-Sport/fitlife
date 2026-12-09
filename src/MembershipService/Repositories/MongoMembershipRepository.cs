using MembershipService.Application;
using MembershipService.Domain;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace MembershipService.Repositories;

/// <summary>Memberships in the collection <c>memberships</c>, with an index on the member id (#1192).</summary>
/// <param name="database">The service's database.</param>
public sealed class MongoMembershipRepository(IMongoDatabase database) : IMembershipRepository
{
    /// <summary>The element of <see cref="MembershipDocument.PendingEvents"/>, which a save appends to and never sets.</summary>
    private static readonly string PendingEventsElement =
        BsonClassMap.LookupClassMap(typeof(MembershipDocument)).GetMemberMap(nameof(MembershipDocument.PendingEvents)).ElementName;

    /// <summary>The index on the member id: not unique, as a member can join again and have two memberships (#1041).</summary>
    private const string MemberIdIndexName = "memberId";

    private readonly IMongoCollection<MembershipDocument> _memberships = database.GetCollection<MembershipDocument>("memberships");
    private readonly Lock _indexLock = new();
    private Task? _index;

    /// <inheritdoc />
    public async Task AddAsync(Membership membership, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(membership);
        await MemberIdIndexAsync().ConfigureAwait(false);
        await _memberships.InsertOneAsync(MembershipDocument.From(membership, version: 1), options: null, cancellationToken).ConfigureAwait(false);
        membership.Version = 1;
    }

    /// <inheritdoc />
    public async Task RemoveAsync(Guid membershipId, CancellationToken cancellationToken)
    {
        await MemberIdIndexAsync().ConfigureAwait(false);
        await _memberships.DeleteOneAsync(membership => membership.Id == membershipId, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task SaveAsync(Membership membership, CancellationToken cancellationToken)
    {
        return SaveAsync(membership, [], cancellationToken);
    }

    /// <inheritdoc />
    public async Task SaveAsync(Membership membership, IReadOnlyList<PendingEvent> pendingEvents, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(membership);
        ArgumentNullException.ThrowIfNull(pendingEvents);
        await MemberIdIndexAsync().ConfigureAwait(false);
        int version = membership.Version;

        // Only the document this copy was read from is changed (#945). One stored before #945 has no Version: it reads as 0
        FilterDefinitionBuilder<MembershipDocument> filter = Builders<MembershipDocument>.Filter;
        FilterDefinition<MembershipDocument> sameVersion = filter.Eq(stored => stored.Version, version);
        if (version == 0)
        {
            sameVersion = filter.Or(sameVersion, filter.Exists(stored => stored.Version, exists: false));
        }

        // Every field is set, as a replace would, except the pending events (#1032): they are appended, so an event the job
        // hasn't removed yet stays, and one it has removed since this copy was read doesn't come back
        var fields = MembershipDocument.From(membership, version + 1).ToBsonDocument();
        fields.Remove("_id");
        fields.Remove(PendingEventsElement);
        UpdateDefinition<MembershipDocument> update = Builders<MembershipDocument>.Update.Combine(
            new BsonDocumentUpdateDefinition<MembershipDocument>(new BsonDocument("$set", fields)),
            Builders<MembershipDocument>.Update.PushEach(stored => stored.PendingEvents, pendingEvents.Select(PendingEventDocument.From)));
        UpdateResult result = await _memberships.UpdateOneAsync(
                filter.And(filter.Eq(stored => stored.Id, membership.Id), sameVersion),
                update,
                cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        if (result.MatchedCount == 0)
        {
            throw new ConcurrencyConflictException($"Membership {membership.Id} was saved by another request since version {version} was read.");
        }

        membership.Version = version + 1;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Guid>> ListMemberIdsAsync(CancellationToken cancellationToken)
    {
        await MemberIdIndexAsync().ConfigureAwait(false);
        // A member who joined again has an ended and a new membership (#1041): listed once
        using IAsyncCursor<Guid> memberIds = await _memberships.DistinctAsync(
            membership => membership.MemberId, FilterDefinition<MembershipDocument>.Empty, cancellationToken: cancellationToken).ConfigureAwait(false);
        return await memberIds.ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<Membership?> FindByMemberIdAsync(Guid memberId, CancellationToken cancellationToken)
    {
        // The newest membership is the current one, after Afsluttet and joining again (#1041)
        await MemberIdIndexAsync().ConfigureAwait(false);
        MembershipDocument? document = await _memberships.Find(membership => membership.MemberId == memberId)
            .SortByDescending(membership => membership.StartDate)
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return document?.ToMembership();
    }

    /// <summary>
    /// Creates the member-id index once per process, as the unique account-id index on <c>members</c> (#170). A creation
    /// that failed (MongoDB not answering yet) is tried again on the next use, instead of failing until the service
    /// restarts, and a database that already has the index keeps it.
    /// </summary>
    private Task MemberIdIndexAsync()
    {
        lock (_indexLock)
        {
            if (_index is null || _index.IsFaulted || _index.IsCanceled)
            {
                _index = _memberships.Indexes.CreateOneAsync(new CreateIndexModel<MembershipDocument>(
                    Builders<MembershipDocument>.IndexKeys.Ascending(membership => membership.MemberId),
                    new CreateIndexOptions { Name = MemberIdIndexName }));
            }

            return _index;
        }
    }

    /// <summary>A membership as stored. The enums are stored by name, so a stored value doesn't change meaning when one is added.</summary>
    internal sealed class MembershipDocument
    {
        [BsonId]
        [BsonGuidRepresentation(GuidRepresentation.Standard)]
        public Guid Id { get; init; }

        [BsonGuidRepresentation(GuidRepresentation.Standard)]
        public Guid MemberId { get; init; }

        [BsonRepresentation(BsonType.String)]
        public MembershipType Type { get; init; }

        [BsonRepresentation(BsonType.String)]
        public MembershipStatus Status { get; init; }

        public DateOnly StartDate { get; init; }

        /// <summary>The month of <see cref="Membership.LastCharge"/>.</summary>
        public DateOnly? ChargedMonth { get; init; }

        public int OwedFees { get; init; }

        public DateOnly? PausedFrom { get; init; }

        public DateOnly? PausedTo { get; init; }

        public DateOnly? LastTrainingDay { get; init; }

        /// <summary>Missing in a document stored before #863: then null, and the next check records the day.</summary>
        public DateOnly? PaymentMissingSince { get; init; }

        public bool PaymentDeadlineAnnounced { get; init; }

        /// <summary>Missing in a document stored before #946: then null, no payment in progress.</summary>
        public DateTimeOffset? PaymentStartedAt { get; init; }

        /// <summary>Missing in a document stored before #1335: then null, and a token without a staff role ends it as before (#1162).</summary>
        public DateTimeOffset? StaffSince { get; init; }

        /// <summary>Raised by each save (#945); missing in a document stored before, which reads as 0.</summary>
        public int Version { get; init; }

        /// <summary>
        /// The integration events not yet published (#1032). A save appends to it and <see cref="MongoPendingEventRepository"/>
        /// removes from it, so neither overwrites the other; missing in a document stored before #1032.
        /// </summary>
        public List<PendingEventDocument> PendingEvents { get; init; } = [];

        public static MembershipDocument From(Membership membership, int version)
        {
            return new MembershipDocument
            {
                Id = membership.Id,
                Version = version,
                MemberId = membership.MemberId,
                Type = membership.Type,
                Status = membership.Status,
                StartDate = membership.StartDate,
                ChargedMonth = membership.LastCharge?.Month,
                OwedFees = membership.OwedFees,
                PausedFrom = membership.PausedFrom,
                PausedTo = membership.PausedTo,
                LastTrainingDay = membership.LastTrainingDay,
                PaymentMissingSince = membership.PaymentMissingSince,
                PaymentDeadlineAnnounced = membership.PaymentDeadlineAnnounced,
                PaymentStartedAt = membership.PaymentStartedAt,
                StaffSince = membership.StaffSince,
            };
        }

        public Membership ToMembership()
        {
            var membership = Membership.Restore(Id, MemberId, Type, Status, StartDate);
            if (ChargedMonth is { } month)
            {
                membership.RestoreLastCharge(new MembershipCharge(month));
            }

            membership.RestoreOwedFees(OwedFees);
            membership.RestorePausePeriod(PausedFrom, PausedTo);
            membership.RestoreLastTrainingDay(LastTrainingDay);
            membership.RestorePaymentDeadline(PaymentMissingSince, PaymentDeadlineAnnounced);
            membership.RestorePaymentStarted(PaymentStartedAt);
            membership.RestoreStaffSince(StaffSince);
            membership.Version = Version;
            return membership;
        }
    }
}
