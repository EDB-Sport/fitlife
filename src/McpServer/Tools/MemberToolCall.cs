using System.Text.Json;
using McpServer.Booking;
using ModelContextProtocol.Protocol;

namespace McpServer.Tools;

/// <summary>
/// One call to Booking for a member tool that changes something (#705): Booking's value as the tool's JSON answer, a rejection as
/// <see cref="MemberToolErrors.For{T}"/>, and no answer as <see cref="MemberToolErrors.Unavailable"/>. Never an exception's text.
/// </summary>
public static class MemberToolCall
{
    /// <summary>Makes the call and turns its answer into the tool's result.</summary>
    /// <typeparam name="T">The value of an ok answer.</typeparam>
    /// <param name="toolName">The tool's MCP name, for the log.</param>
    /// <param name="call">The call to Booking.</param>
    /// <param name="logger">Logs why Booking couldn't answer; never the caller's header (TEAM003).</param>
    /// <returns>The tool's result.</returns>
    public static async Task<CallToolResult> RunAsync<T>(string toolName, Func<Task<BookingAnswer<T>>> call, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(call);
        ArgumentNullException.ThrowIfNull(logger);
        BookingAnswer<T> answer;
        try
        {
            answer = await call().ConfigureAwait(false);
        }
        catch (BookingUnavailableException exception)
        {
            if (logger.IsEnabled(LogLevel.Warning))
            {
                logger.LogWarning(exception, "Booking couldn't answer {Tool}", toolName);
            }

            return MemberToolErrors.Unavailable();
        }

        if (!answer.IsOk)
        {
            return MemberToolErrors.For(answer);
        }

        return new CallToolResult { Content = [new TextContentBlock { Text = JsonSerializer.Serialize(answer.Value, JsonSerializerOptions.Web) }] };
    }
}
