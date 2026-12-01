using McpServer.Guardrails;
using ModelContextProtocol.Protocol;

namespace McpServer.Tools;

/// <summary>
/// The scope check every member tool starts with (#977): without the tool's scope in the caller's token it answers a tool error and
/// sends nothing to Booking. It narrows what a token can do through a tool and grants nothing: who may do it is still Booking's to say
/// (PA3).
/// </summary>
public static class ScopeGate
{
    /// <summary>Checks that the caller's token has the tool's scope.</summary>
    /// <param name="scope">The tool's scope.</param>
    /// <param name="authorization">The request's <c>Authorization</c> header, or <see langword="null"/> when it has none.</param>
    /// <returns>
    /// <see langword="null"/> when the tool may go on; otherwise the tool error to answer with, which says to log in (no token) or
    /// names the missing scope.
    /// </returns>
    public static CallToolResult? Refusal(string scope, string? authorization)
    {
        ArgumentException.ThrowIfNullOrEmpty(scope);
        IReadOnlyList<string>? scopes = CallerAccount.ScopesFrom(authorization);
        if (scopes is null)
        {
            return MemberToolErrors.NoToken();
        }

        if (!scopes.Contains(scope, StringComparer.Ordinal))
        {
            return MemberToolErrors.MissingScope(scope);
        }

        return null;
    }
}
