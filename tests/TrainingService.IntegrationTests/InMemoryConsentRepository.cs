using System.Collections.Concurrent;
using TrainingService.Domain;
using TrainingService.Repositories;

namespace TrainingService.IntegrationTests;

/// <summary>The Samtykke in memory, so the endpoint tests need no MongoDB; <c>MongoConsentRepositoryTests</c> covers the real one.</summary>
internal sealed class InMemoryConsentRepository : IConsentRepository
{
    private readonly ConcurrentDictionary<(Guid MemberId, Guid TrainerId), Consent> _consents = new();

    /// <inheritdoc />
    public Task<Consent?> FindAsync(Guid memberId, Guid trainerId, CancellationToken cancellationToken)
    {
        _consents.TryGetValue((memberId, trainerId), out Consent? consent);
        return Task.FromResult(consent);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<Consent>> ListGivenAsync(Guid memberId, CancellationToken cancellationToken)
    {
        IReadOnlyList<Consent> given = [.. _consents.Values.Where(consent => consent.MemberId == memberId && consent.IsGiven).OrderBy(consent => consent.GivenAt)];
        return Task.FromResult(given);
    }

    /// <inheritdoc />
    public Task SaveAsync(Consent consent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(consent);
        _consents[(consent.MemberId, consent.TrainerId)] = consent;
        return Task.CompletedTask;
    }
}
