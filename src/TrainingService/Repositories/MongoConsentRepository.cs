using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;
using TrainingService.Domain;

namespace TrainingService.Repositories;

/// <summary>The Samtykke in the <c>consents</c> collection, keyed by member and trainer, so there is one per pair (#1112).</summary>
/// <param name="database">The service's database.</param>
public sealed class MongoConsentRepository(IMongoDatabase database) : IConsentRepository
{
    private readonly IMongoCollection<ConsentDocument> _consents = database.GetCollection<ConsentDocument>("consents");

    /// <inheritdoc />
    public async Task<Consent?> FindAsync(Guid memberId, Guid trainerId, CancellationToken cancellationToken)
    {
        ConsentDocument? document = await _consents.Find(consent => consent.Id == Key(memberId, trainerId))
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return document?.ToConsent();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Consent>> ListGivenAsync(Guid memberId, CancellationToken cancellationToken)
    {
        List<ConsentDocument> given = await _consents.Find(consent => consent.MemberId == memberId && consent.WithdrawnAt == null)
            .SortBy(consent => consent.GivenAt)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. given.Select(document => document.ToConsent())];
    }

    /// <inheritdoc />
    public Task SaveAsync(Consent consent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(consent);
        var document = ConsentDocument.From(consent);
        return _consents.ReplaceOneAsync(stored => stored.Id == document.Id, document, new ReplaceOptions { IsUpsert = true }, cancellationToken);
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

        public static ConsentDocument From(Consent consent)
        {
            return new ConsentDocument
            {
                Id = Key(consent.MemberId, consent.TrainerId),
                MemberId = consent.MemberId,
                TrainerId = consent.TrainerId,
                GivenAt = consent.GivenAt.UtcDateTime,
                WithdrawnAt = consent.WithdrawnAt?.UtcDateTime,
            };
        }

        public Consent ToConsent()
        {
            DateTimeOffset? withdrawnAt = null;
            if (WithdrawnAt is { } withdrawn)
            {
                withdrawnAt = new DateTimeOffset(DateTime.SpecifyKind(withdrawn, DateTimeKind.Utc));
            }

            return Consent.Restore(MemberId, TrainerId, new DateTimeOffset(DateTime.SpecifyKind(GivenAt, DateTimeKind.Utc)), withdrawnAt);
        }
    }
}
