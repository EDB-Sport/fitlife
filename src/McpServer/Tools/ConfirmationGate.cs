using ModelContextProtocol.Protocol;

namespace McpServer.Tools;

/// <summary>Placeholder until the red test is green (#704).</summary>
public static class ConfirmationGate
{
    /// <summary>Not built yet.</summary>
    /// <param name="toolName">The tool.</param>
    /// <param name="classSessionId">The class session.</param>
    /// <param name="confirm">Whether to run.</param>
    /// <param name="action">The call.</param>
    /// <returns>Always runs the call.</returns>
    public static Task<CallToolResult> RunAsync(string toolName, Guid classSessionId, bool confirm, Func<Task<CallToolResult>> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentException.ThrowIfNullOrEmpty(toolName);
        ArgumentOutOfRangeException.ThrowIfEqual(classSessionId, Guid.Empty);
        _ = confirm;
        return action();
    }
}
