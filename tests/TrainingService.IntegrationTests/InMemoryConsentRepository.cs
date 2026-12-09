using System.Collections.Concurrent;
using TrainingService.Domain;
using TrainingService.Repositories;

namespace TrainingService.IntegrationTests;

/// <summary>The Samtykke in memory, so the endpoint tests need no MongoDB; <c>MongoConsentRepositoryTests</c> covers the real one.</summary>
internal sealed class InMemoryConsentRepository : IConsentRepository
{
    private readonly ConcurrentDictionary<(Guid MemberId, Guid TrainerId), Consent> _consents = new();
    private readonly ConcurrentDictionary<(Guid MemberId, Guid TrainerId), int> _saves = new();
    private readonly ConcurrentDictionary<(Guid MemberId, Guid TrainerId), bool> _changedByAnotherRequest = new();

    /// <summary>How many times the member's Samtykke to the trainer was saved.</summary>
    /// <param name="memberId">The member.</param>
    /// <param name="trainerId">The trainer's account id.</param>
    /// <returns>The number of saves.</returns>
    public int SavesFor(Guid memberId, Guid trainerId)
    {
        return _saves.GetValueOrDefault((memberId, trainerId));
    }

    /// <summary>The next save of the member's Samtykke to the trainer finds that another request saved it since it was read.</summary>
    /// <param name="memberId">The member.</param>
    /// <param name="trainerId">The trainer's account id.</param>
    public void ChangedByAnotherRequest(Guid memberId, Guid trainerId)
    {
        _changedByAnotherRequest[(memberId, trainerId)] = true;
    }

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
        (Guid MemberId, Guid TrainerId) key = (consent.MemberId, consent.TrainerId);
        if (_changedByAnotherRequest.TryRemove(key, out _))
        {
            throw new ConcurrencyConflictException($"The Samtykke of {consent.MemberId} to {consent.TrainerId} was saved by another request.");
        }

        _consents[key] = consent;
        _saves.AddOrUpdate(key, 1, (_, saves) => saves + 1);
        return Task.CompletedTask;
    }
}
