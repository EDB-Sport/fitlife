using System.Text.Json;
using ModelContextProtocol.Protocol;

namespace McpServer.Tools;

/// <summary>
/// The confirmation step every member tool that changes something goes through (#704, #215): without <c>confirm: true</c> it answers
/// what the tool would do (the tool's name and the class session) and sends nothing to Booking; with it, it runs the call. Whether
/// the change is allowed is Booking's to say (PA3): the gate only asks the member to confirm first.
/// </summary>
public static class ConfirmationGate
{
    /// <summary>Runs <paramref name="action"/> only when the member confirmed.</summary>
    /// <param name="toolName">The tool's MCP name, e.g. <c>reserve_seat</c>.</param>
    /// <param name="classSessionId">The class session the tool would act on.</param>
    /// <param name="confirm">The tool's <c>confirm</c> input.</param>
    /// <param name="action">The call to Booking.</param>
    /// <returns>The call's result, or, without <paramref name="confirm"/>, what the call would do.</returns>
    public static async Task<CallToolResult> RunAsync(string toolName, Guid classSessionId, bool confirm, Func<Task<CallToolResult>> action)
    {
        ArgumentException.ThrowIfNullOrEmpty(toolName);
        ArgumentNullException.ThrowIfNull(action);
        if (confirm)
        {
            return await action().ConfigureAwait(false);
        }

        var wouldDo = new WouldDo(toolName, classSessionId, Confirmed: false, $"Nothing was sent. Call {toolName} again with confirm: true to do it.");
        return new CallToolResult { Content = [new TextContentBlock { Text = JsonSerializer.Serialize(wouldDo, JsonSerializerOptions.Web) }] };
    }

    private sealed record WouldDo(string Tool, Guid ClassSessionId, bool Confirmed, string Message);
}
