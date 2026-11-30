using FitLife.Authentication;
using Microsoft.IdentityModel.JsonWebTokens;

namespace MemberPortal.Web.DevTools;

/// <summary>What the status page shows of a log-in's token (#718): the account id and the roles. The token itself stays on the server.</summary>
/// <param name="AccountId">The id of the account, the token's <c>sub</c> claim.</param>
/// <param name="Roles">The token's roles.</param>
public sealed record TokenSummary(string AccountId, IReadOnlyList<string> Roles)
{
    /// <summary>Reads the claims without checking the signature: the services check the token on each call.</summary>
    /// <param name="accessToken">Identity's token.</param>
    /// <returns>The summary, or <see langword="null"/> when the token is no JWT.</returns>
    public static TokenSummary? Read(string accessToken)
    {
        JsonWebToken token;
        try
        {
            token = new JsonWebToken(accessToken);
        }
        catch (ArgumentException)
        {
            return null;
        }

        return new TokenSummary(
            token.Subject,
            [.. token.Claims.Where(claim => string.Equals(claim.Type, FitLifeJwt.RoleClaim, StringComparison.Ordinal)).Select(claim => claim.Value)]);
    }
}
