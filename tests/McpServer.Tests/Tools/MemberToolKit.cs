using System.Text.Json;
using Microsoft.AspNetCore.Http;
using ModelContextProtocol.Protocol;

namespace McpServer.Tests.Tools;

/// <summary>What the tests of the member tools that change something share (#705): the caller's request and the result's text.</summary>
internal static class MemberToolKit
{
    public const string Authorization = "Bearer header.payload.signature";

    public static readonly Guid ClassSessionId = Guid.Parse("6f1f6d0e-0b0e-4a6e-9a43-3c6a0d6f0011");

    /// <summary>The request to <c>/mcp</c> with the member's <c>Authorization</c> header.</summary>
    public static IHttpContextAccessor Request()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.Authorization = Authorization;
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
