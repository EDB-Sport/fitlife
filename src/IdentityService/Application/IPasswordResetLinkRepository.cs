using IdentityService.Domain;

namespace IdentityService.Application;

/// <summary>Stores Nulstillingslinks (#1097), each by the hash of its token. The token itself is never stored.</summary>
public interface IPasswordResetLinkRepository
{
    /// <summary>Adds the new link.</summary>
    /// <param name="link">The link, unused.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that completes when the link is stored.</returns>
    Task AddAsync(PasswordResetLink link, CancellationToken cancellationToken);

    /// <summary>Finds the link whose token has the hash.</summary>
    /// <param name="tokenHash">The hash of the token, from <see cref="PasswordResetLink.HashToken"/>.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The link, or <see langword="null"/> when no link has that hash.</returns>
    Task<PasswordResetLink?> FindByTokenHashAsync(string tokenHash, CancellationToken cancellationToken);

    /// <summary>Stores that the link is used, only if the stored link is still unused, so two requests can't both use it.</summary>
    /// <param name="link">The link, after <see cref="PasswordResetLink.Use"/>.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns><see langword="true"/> when this call used it; <see langword="false"/> when it was used before or is gone.</returns>
    Task<bool> SaveUsedAsync(PasswordResetLink link, CancellationToken cancellationToken);
}
