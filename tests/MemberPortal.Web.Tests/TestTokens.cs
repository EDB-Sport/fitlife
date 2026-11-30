using System.Text;
using System.Text.Json;

namespace MemberPortal.Web.Tests;

/// <summary>Tokens shaped as Identity's (ADR 009): the account's id in <c>sub</c> and one <c>role</c> claim per role. Not signed: the portal only reads them.</summary>
internal static class TestTokens
{
    /// <summary>A token with these roles.</summary>
    /// <param name="roles">The glossary's names of the roles.</param>
    /// <returns>The token.</returns>
    public static string WithRoles(params string[] roles)
    {
        // One role is a string and several are an array, as a JWT writes them
        object role = roles;
        if (roles.Length == 1)
        {
            role = roles[0];
        }

        string header = Encode(new Dictionary<string, object>(StringComparer.Ordinal) { ["alg"] = "HS256", ["typ"] = "JWT" });
        string payload = Encode(new Dictionary<string, object>(StringComparer.Ordinal) { ["sub"] = "7d0c6a4e-3a52-4f7e-9d43-1c2b8f0e5a11", ["role"] = role });
        return $"{header}.{payload}.c2lnbmF0dXJl";
    }

    private static string Encode(Dictionary<string, object> part)
    {
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(part)))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
