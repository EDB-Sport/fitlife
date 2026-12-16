using IdentityService.Application;
using IdentityService.Domain;
using MongoDB.Driver;

namespace IdentityService.Repositories;

/// <summary>
/// Stores Nulstillingslinks in the <c>password_reset_links</c> collection (#1097). A unique index on the token's hash finds a link.
/// The index is created on first use, so nothing connects when the repository is registered.
/// </summary>
public sealed class MongoPasswordResetLinkRepository : IPasswordResetLinkRepository, IDisposable
{
    private readonly IMongoCollection<PasswordResetLinkDocument> _links;
    private readonly SemaphoreSlim _indexLock = new(1, 1);
    private bool _indexCreated;

    /// <summary>Uses the <c>password_reset_links</c> collection of the database.</summary>
    /// <param name="database">The service's own database.</param>
    public MongoPasswordResetLinkRepository(IMongoDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        _links = database.GetCollection<PasswordResetLinkDocument>("password_reset_links");
    }

    /// <inheritdoc />
    public async Task AddAsync(PasswordResetLink link, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(link);
        await EnsureIndexAsync(cancellationToken).ConfigureAwait(false);
        var document = new PasswordResetLinkDocument
        {
            Id = link.Id,
            AccountId = link.AccountId,
            TokenHash = link.TokenHash,
            ExpiresAt = link.ExpiresAt.UtcDateTime,
            UsedAt = link.UsedAt?.UtcDateTime,
        };
        await _links.InsertOneAsync(document, options: null, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<PasswordResetLink?> FindByTokenHashAsync(string tokenHash, CancellationToken cancellationToken)
    {
        await EnsureIndexAsync(cancellationToken).ConfigureAwait(false);
        PasswordResetLinkDocument? document = await _links
            .Find(stored => stored.TokenHash == tokenHash)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (document is null)
        {
            return null;
        }

        return new PasswordResetLink(
            document.Id,
            document.AccountId,
            document.TokenHash,
            new DateTimeOffset(DateTime.SpecifyKind(document.ExpiresAt, DateTimeKind.Utc)),
            document.UsedAt is { } usedAt ? new DateTimeOffset(DateTime.SpecifyKind(usedAt, DateTimeKind.Utc)) : null);
    }

    /// <inheritdoc />
    public async Task<bool> SaveUsedAsync(PasswordResetLink link, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(link);
        if (link.UsedAt is not { } usedAt)
        {
            throw new ArgumentException("Only a used link can be saved as used.", nameof(link));
        }

        UpdateResult result = await _links.UpdateOneAsync(
            stored => stored.Id == link.Id && stored.UsedAt == null,
            Builders<PasswordResetLinkDocument>.Update.Set(stored => stored.UsedAt, usedAt.UtcDateTime),
            options: null,
            cancellationToken).ConfigureAwait(false);
        return result.ModifiedCount == 1;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _indexLock.Dispose();
    }

    private async Task EnsureIndexAsync(CancellationToken cancellationToken)
    {
        if (_indexCreated)
        {
            return;
        }

        await _indexLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!_indexCreated)
            {
                var uniqueTokenHash = new CreateIndexModel<PasswordResetLinkDocument>(
                    Builders<PasswordResetLinkDocument>.IndexKeys.Ascending(stored => stored.TokenHash),
                    new CreateIndexOptions { Name = "token_hash_unique", Unique = true });
                await _links.Indexes.CreateOneAsync(uniqueTokenHash, options: null, cancellationToken).ConfigureAwait(false);
                _indexCreated = true;
            }
        }
        finally
        {
            _indexLock.Release();
        }
    }
}
