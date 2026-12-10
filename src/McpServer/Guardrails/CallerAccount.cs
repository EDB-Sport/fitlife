using FitLife.Authentication;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace McpServer.Guardrails;

/// <summary>
/// Who a request to <c>/mcp</c> comes from, as its bearer token says: the account in <see cref="FitLifeJwt.AccountIdClaim"/> (#216)
/// and the scopes in <see cref="FitLifeJwt.ScopeClaim"/> (#977). The signature isn't checked: the server holds no signing key. The
/// account id only picks the rate limit and goes in the call log, and a scope only decides whether the call is sent on. Booking checks
/// every forwarded token, so a forged one gets nothing there.
/// </summary>
public static class CallerAccount
{
    private const string BearerPrefix = "Bearer ";

    /// <summary>Reads the account id from an <c>Authorization</c> header.</summary>
    /// <param name="authorizationHeader">The header's value, or <see langword="null"/> when the request has none.</param>
    /// <returns>The account id, or <see langword="null"/> when the header holds no bearer token with a <c>sub</c>.</returns>
    public static string? AccountIdFrom(string? authorizationHeader)
    {
        JsonWebToken? token = TokenFrom(authorizationHeader);
        if (token is null || !token.TryGetPayloadValue(FitLifeJwt.AccountIdClaim, out string accountId) || string.IsNullOrEmpty(accountId))
        {
            return null;
        }

        return accountId;
    }

    /// <summary>Reads the scopes from an <c>Authorization</c> header.</summary>
    /// <param name="authorizationHeader">The header's value, or <see langword="null"/> when the request has none.</param>
    /// <returns>The token's scopes, empty when it has none; or <see langword="null"/> when the header holds no bearer token.</returns>
    public static IReadOnlyList<string>? ScopesFrom(string? authorizationHeader)
    {
        JsonWebToken? token = TokenFrom(authorizationHeader);
        if (token is null)
        {
            return null;
        }

        if (!token.TryGetPayloadValue(FitLifeJwt.ScopeClaim, out string scopes) || scopes is null)
        {
            return [];
        }

        return scopes.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    private static JsonWebToken? TokenFrom(string? authorizationHeader)
    {
        if (authorizationHeader is null || !authorizationHeader.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        try
        {
            return new JsonWebToken(authorizationHeader[BearerPrefix.Length..]);
        }
        catch (ArgumentException)
        {
            // Not a JWT: no three parts, or a part that isn't base64url JSON (SecurityTokenMalformedException is an ArgumentException)
            return null;
        }
    }
}
