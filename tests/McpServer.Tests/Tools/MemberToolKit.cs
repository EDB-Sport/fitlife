using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using ModelContextProtocol.Protocol;

namespace McpServer.Tests.Tools;

/// <summary>What the tests of the member tools that change something share (#705): the caller's request and the result's text.</summary>
internal static class MemberToolKit
{
    public const string ReadScope = "reservations:read";

    public const string WriteScope = "reservations:write";

    public static readonly Guid ClassSessionId = Guid.Parse("6f1f6d0e-0b0e-4a6e-9a43-3c6a0d6f0011");

    /// <summary>The <c>Authorization</c> header of a member: a token with both scopes.</summary>
    public static readonly string Authorization = BearerWith($"{ReadScope} {WriteScope}");

    /// <summary>A bearer header with a token whose <c>scope</c> claim is <paramref name="scope"/>; <see langword="null"/> leaves the claim out.</summary>
    public static string BearerWith(string? scope)
    {
        var claims = new Dictionary<string, object>(StringComparer.Ordinal) { ["sub"] = "2f0c5d4e-0000-4000-8000-000000000001" };
        if (scope is not null)
        {
            claims["scope"] = scope;
        }

        // Unsigned is enough: the server holds no signing key, and Booking checks every forwarded token
        return "Bearer " + new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor { Claims = claims });
    }

    /// <summary>The request to <c>/mcp</c> with the member's <c>Authorization</c> header.</summary>
    public static IHttpContextAccessor Request()
    {
        return Request(Authorization);
    }

    /// <summary>The request to <c>/mcp</c> with this <c>Authorization</c> header, or without one.</summary>
    public static IHttpContextAccessor Request(string? authorization)
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.Authorization = authorization;
        return new HttpContextAccessor { HttpContext = context };
    }

    public static string Text(CallToolResult result)
    {
        return result.Content.OfType<TextContentBlock>().Single().Text;
    }

    /// <summary>The result's JSON, read into a document the caller disposes.</summary>
    public static JsonDocument Parse(CallToolResult result)
    {
        return JsonDocument.Parse(Text(result));
    }
}
