using System.Security.Claims;
using System.Text;
using FitLife.Authentication;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace FitLife.Contracts.Testing;

/// <summary>Tokens signed with the test key, as IdentityService would issue them (#260, #169, #894), in one place for every service's integration tests (#1069).</summary>
public static class TestTokens
{
    /// <summary>The key every service in the integration tests trusts (<see cref="JwtSigningKeySetUp"/>).</summary>
    public const string SigningKey = "test-signing-key-for-integration-tests";

    /// <summary>A key the services don't know.</summary>
    public const string OtherKey = "a-key-that-the-integration-tests-never-trust";

    /// <summary>A token for the account with the given role, valid for 30 minutes.</summary>
    /// <param name="accountId">The account id, the <c>sub</c> claim.</param>
    /// <param name="role">The role claim.</param>
    /// <param name="key">The key the token is signed with.</param>
    /// <returns>The signed token.</returns>
    public static string For(Guid accountId, string role = FitLifeRoles.Medlem, string key = SigningKey)
    {
        return For(accountId.ToString(), role, key);
    }

    /// <summary>A token for the account with the given role, valid for 30 minutes.</summary>
    /// <param name="accountId">The account id, the <c>sub</c> claim; any text, e.g. one that is not an account id.</param>
    /// <param name="role">The role claim.</param>
    /// <param name="key">The key the token is signed with.</param>
    /// <returns>The signed token.</returns>
    public static string For(string accountId, string role = FitLifeRoles.Medlem, string key = SigningKey)
    {
        DateTime now = TimeProvider.System.GetUtcNow().UtcDateTime;
        return Sign([new Claim(FitLifeJwt.AccountIdClaim, accountId), new Claim(FitLifeJwt.RoleClaim, role)], key, notBefore: now.AddMinutes(-1), expires: now.AddMinutes(30));
    }

    /// <summary>A token that was valid for 30 minutes and ran out 10 minutes ago: longer than the 5 minutes of clock skew a token is given.</summary>
    /// <param name="accountId">The account id, the <c>sub</c> claim.</param>
    /// <param name="role">The role claim.</param>
    /// <returns>The signed token.</returns>
    public static string Expired(Guid accountId, string role = FitLifeRoles.Medlem)
    {
        DateTime now = TimeProvider.System.GetUtcNow().UtcDateTime;
        return Sign([new Claim(FitLifeJwt.AccountIdClaim, accountId.ToString()), new Claim(FitLifeJwt.RoleClaim, role)], SigningKey, notBefore: now.AddMinutes(-40), expires: now.AddMinutes(-10));
    }

    /// <summary>A staff token for the account (#894): the role Træner or Admin.</summary>
    /// <param name="accountId">The account id, the <c>sub</c> claim.</param>
    /// <param name="role">The staff role claim: <see cref="FitLifeRoles.Traener"/> or <see cref="FitLifeRoles.Admin"/>.</param>
    /// <returns>The signed token.</returns>
    public static string ForStaff(string accountId, string role)
    {
        return For(accountId, role);
    }

    /// <summary>A valid token with a role but no account id.</summary>
    /// <returns>The signed token.</returns>
    public static string WithoutAccountId()
    {
        DateTime now = TimeProvider.System.GetUtcNow().UtcDateTime;
        return Sign([new Claim(FitLifeJwt.RoleClaim, FitLifeRoles.Medlem)], SigningKey, notBefore: now.AddMinutes(-1), expires: now.AddMinutes(30));
    }

    /// <summary>A new account id, so no test sees another test's member.</summary>
    /// <returns>The account id.</returns>
    public static string NewAccountId()
    {
        return "account-" + Guid.NewGuid().ToString("N");
    }

    private static string Sign(Claim[] claims, string key, DateTime notBefore, DateTime expires)
    {
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = FitLifeJwt.Issuer,
            Audience = FitLifeJwt.Audience,
            Subject = new ClaimsIdentity(claims),
            NotBefore = notBefore,
            IssuedAt = notBefore,
            Expires = expires,
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)), SecurityAlgorithms.HmacSha256),
        };
        return new JsonWebTokenHandler().CreateToken(descriptor);
    }
}
