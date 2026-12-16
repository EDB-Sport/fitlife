using System.Collections.Concurrent;
using IdentityService.Application;
using IdentityService.Domain;

namespace IdentityService.IntegrationTests.Accounts;

/// <summary>Nulstillingslinks in memory, so the endpoint tests need no MongoDB. A link is used once, as in MongoPasswordResetLinkRepository.</summary>
internal sealed class InMemoryPasswordResetLinkRepository : IPasswordResetLinkRepository
{
    private readonly ConcurrentDictionary<string, PasswordResetLink> _links = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<Guid, bool> _used = new();

    /// <summary>The stored links.</summary>
    public ICollection<PasswordResetLink> Links => _links.Values;

    public Task AddAsync(PasswordResetLink link, CancellationToken cancellationToken)
    {
        _links[link.TokenHash] = link;
        return Task.CompletedTask;
    }

    public Task<PasswordResetLink?> FindByTokenHashAsync(string tokenHash, CancellationToken cancellationToken)
    {
        return Task.FromResult(_links.GetValueOrDefault(tokenHash));
    }

    public Task<bool> SaveUsedAsync(PasswordResetLink link, CancellationToken cancellationToken)
    {
        return Task.FromResult(_links.ContainsKey(link.TokenHash) && _used.TryAdd(link.Id, true));
    }
}
