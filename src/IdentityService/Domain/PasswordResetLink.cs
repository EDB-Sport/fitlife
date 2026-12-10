using System.Security.Cryptography;
using System.Text;

namespace IdentityService.Domain;

/// <summary>
/// Nulstillingslink (GLOSSARY.md, #1097): a link, sent by e-mail, that sets a new password for one account once, within
/// <see cref="Lifetime"/>. The aggregate root holds only the hash of the link's token, never the token.
/// </summary>
public sealed class PasswordResetLink
{
    /// <summary>How long a link can be used after it is created.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(1);

    internal PasswordResetLink(Guid id, Guid accountId, string tokenHash, DateTimeOffset expiresAt, DateTimeOffset? usedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tokenHash);
        Id = id;
        AccountId = accountId;
        TokenHash = tokenHash;
        ExpiresAt = expiresAt;
        UsedAt = usedAt;
    }

    /// <summary>The link's id.</summary>
    public Guid Id { get; }

    /// <summary>The id of the account whose password the link sets.</summary>
    public Guid AccountId { get; }

    /// <summary>The SHA-256 hash of the link's token (<see cref="HashToken"/>), so a copy of the database can't use a link.</summary>
    public string TokenHash { get; }

    /// <summary>From when the link can no longer be used.</summary>
    public DateTimeOffset ExpiresAt { get; }

    /// <summary>When the link was used, or <see langword="null"/> while it is unused.</summary>
    public DateTimeOffset? UsedAt { get; private set; }

    /// <summary>Creates a link for the account, valid for <see cref="Lifetime"/> from <paramref name="now"/>.</summary>
    /// <param name="accountId">The account whose password the link sets.</param>
    /// <param name="token">The link's random token. Only its hash is kept.</param>
    /// <param name="now">The time it is created.</param>
    /// <returns>The new, unused link.</returns>
    /// <exception cref="ArgumentException">The token is missing.</exception>
    public static PasswordResetLink Create(Guid accountId, string token, DateTimeOffset now)
    {
        return new PasswordResetLink(Guid.NewGuid(), accountId, HashToken(token), now + Lifetime, usedAt: null);
    }

    /// <summary>The hash a link keeps of its token: SHA-256, hex. The token is random and long, so it needs no salt.</summary>
    /// <param name="token">The token from the link.</param>
    /// <returns>The hash, the same for the same token.</returns>
    /// <exception cref="ArgumentException">The token is missing.</exception>
    public static string HashToken(string token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }

    /// <summary>Uses the link, when it is unused and within its hour. Otherwise nothing changes.</summary>
    /// <param name="now">The time it is used.</param>
    /// <returns>Whether it is used now, was used before, or has expired.</returns>
    public PasswordResetLinkOutcome Use(DateTimeOffset now)
    {
        if (UsedAt is not null)
        {
            return PasswordResetLinkOutcome.AlreadyUsed;
        }

        if (now >= ExpiresAt)
        {
            return PasswordResetLinkOutcome.Expired;
        }

        UsedAt = now;
        return PasswordResetLinkOutcome.Used;
    }
}
