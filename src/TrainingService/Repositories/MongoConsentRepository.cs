using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;
using TrainingService.Domain;

namespace TrainingService.Repositories;

/// <summary>The Samtykke in the <c>consents</c> collection, keyed by member and trainer, so there is one per pair (#1112).</summary>
/// <param name="database">The service's database.</param>
public sealed class MongoConsentRepository(IMongoDatabase database) : IConsentRepository
{
    /// <summary>The index on the member id: the collection is looked up by it (#1333).</summary>
    private const string MemberIdIndexName = "memberId";

    private readonly IMongoCollection<ConsentDocument> _consents = database.GetCollection<ConsentDocument>("consents");
    private readonly Lock _indexLock = new();
    private Task? _index;

    /// <inheritdoc />
    public async Task<Consent?> FindAsync(Guid memberId, Guid trainerId, CancellationToken cancellationToken)
    {
        await MemberIdIndexAsync().ConfigureAwait(false);
        ConsentDocument? document = await _consents.Find(consent => consent.Id == Key(memberId, trainerId))
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return document?.ToConsent();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Consent>> ListGivenAsync(Guid memberId, CancellationToken cancellationToken)
    {
        await MemberIdIndexAsync().ConfigureAwait(false);
        List<ConsentDocument> given = await _consents.Find(consent => consent.MemberId == memberId && consent.WithdrawnAt == null)
            .SortBy(consent => consent.GivenAt)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. given.Select(document => document.ToConsent())];
    }

    /// <inheritdoc />
    public async Task SaveAsync(Consent consent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(consent);
        await MemberIdIndexAsync().ConfigureAwait(false);
        int version = consent.Version;
        var document = ConsentDocument.From(consent, version + 1);
        try
        {
            if (version == 0)
            {
                await _consents.InsertOneAsync(document, options: null, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                ReplaceOneResult result = await _consents.ReplaceOneAsync(
                        stored => stored.Id == document.Id && stored.Version == version, document, cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                if (result.MatchedCount == 0)
                {
                    throw new ConcurrencyConflictException(
                        $"The Samtykke of {consent.MemberId} to {consent.TrainerId} was saved by another request since version {version} was read.");
                }
            }
        }
        catch (MongoWriteException exception) when (exception.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            // Another request gave it first
            throw new ConcurrencyConflictException($"The Samtykke of {consent.MemberId} to {consent.TrainerId} was given by another request.", exception);
        }

        consent.Version = version + 1;
    }

    /// <summary>
    /// Creates the member-id index once per process, as the unique account-id index on <c>members</c> (#170). A creation
    /// that failed (MongoDB not answering yet) is tried again on the next use, instead of failing until the service
    /// restarts, and a database that already has the index keeps it (#1333).
    /// </summary>
    private Task MemberIdIndexAsync()
    {
        lock (_indexLock)
        {
            if (_index is null || _index.IsFaulted || _index.IsCanceled)
            {
                _index = _consents.Indexes.CreateOneAsync(new CreateIndexModel<ConsentDocument>(
                    Builders<ConsentDocument>.IndexKeys.Ascending(consent => consent.MemberId),
                    new CreateIndexOptions { Name = MemberIdIndexName }));
            }

            return _index;
        }
    }

    private static string Key(Guid memberId, Guid trainerId)
    {
        return $"{memberId:N}:{trainerId:N}";
    }

    /// <summary>A Samtykke as stored: its id is the member and the trainer, the times are BSON dates (UTC).</summary>
    private sealed class ConsentDocument
    {
        [BsonId]
        public string Id { get; init; } = string.Empty;

        [BsonGuidRepresentation(GuidRepresentation.Standard)]
        public Guid MemberId { get; init; }

        [BsonGuidRepresentation(GuidRepresentation.Standard)]
        public Guid TrainerId { get; init; }

        public DateTime GivenAt { get; init; }

        public DateTime? WithdrawnAt { get; init; }

        public int Version { get; init; }

        public static ConsentDocument From(Consent consent, int version)
        {
            return new ConsentDocument
            {
                Id = Key(consent.MemberId, consent.TrainerId),
                MemberId = consent.MemberId,
                TrainerId = consent.TrainerId,
                GivenAt = consent.GivenAt.UtcDateTime,
                WithdrawnAt = consent.WithdrawnAt?.UtcDateTime,
                Version = version,
            };
        }

        public Consent ToConsent()
        {
            DateTimeOffset? withdrawnAt = null;
            if (WithdrawnAt is { } withdrawn)
            {
                withdrawnAt = new DateTimeOffset(DateTime.SpecifyKind(withdrawn, DateTimeKind.Utc));
            }

            return Consent.Restore(MemberId, TrainerId, new DateTimeOffset(DateTime.SpecifyKind(GivenAt, DateTimeKind.Utc)), withdrawnAt, Version);
        }
    }
}
