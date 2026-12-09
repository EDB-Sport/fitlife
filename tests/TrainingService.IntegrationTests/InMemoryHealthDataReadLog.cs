using System.Collections.Concurrent;
using TrainingService.Domain;
using TrainingService.Repositories;

namespace TrainingService.IntegrationTests;

/// <summary>The log of helbredsdata reads in memory, so the endpoint tests need no MongoDB.</summary>
internal sealed class InMemoryHealthDataReadLog : IHealthDataReadLog
{
    private readonly ConcurrentQueue<HealthDataRead> _reads = new();

    /// <inheritdoc />
    public Task AddAsync(HealthDataRead read, CancellationToken cancellationToken)
    {
        _reads.Enqueue(read);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<HealthDataRead>> ListForMemberAsync(Guid memberId, CancellationToken cancellationToken)
    {
        IReadOnlyList<HealthDataRead> reads = [.. _reads.Where(read => read.MemberId == memberId).OrderByDescending(read => read.ReadAt)];
        return Task.FromResult(reads);
    }
}
