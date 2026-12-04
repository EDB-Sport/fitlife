using System.Globalization;
using System.Text.Json;
using McpServer.Booking;
using ModelContextProtocol.Protocol;

namespace McpServer.Tools;

/// <summary>
/// The confirmation step every member tool that changes something goes through (#704, #215): without <c>confirm: true</c> it answers
/// what the tool would do and sends nothing that changes anything; with it, it runs the call. What it would do names the class
/// session as the member knows it (#1293): its class type, centre and start in Danish time, read from Booking with
/// <c>GET /class-sessions/{id}</c>, so the assistant can ask "Spinning, Aarhus C, 03.12.2026 kl. 18:00?". It is the assistant that
/// asks the member; whether the change is allowed is Booking's to say (PA3), and Booking's rules are the real guard.
/// </summary>
public static class ConfirmationGate
{
    // Europe/Copenhagen is the IANA id, which .NET 10 accepts on Windows and Linux; the runtime image installs tzdata for it (Dockerfile)
    private static readonly TimeZoneInfo DanishTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Copenhagen");

    /// <summary>Runs <paramref name="action"/> only when the member confirmed.</summary>
    /// <param name="toolName">The tool's MCP name, e.g. <c>reserve_seat</c>.</param>
    /// <param name="classSessionId">The class session the tool would act on.</param>
    /// <param name="confirm">The tool's <c>confirm</c> input.</param>
    /// <param name="findClassSession">
    /// Reads the class session from Booking (<see cref="IBookingClient.GetClassSessionAsync"/>) to name it, only without <paramref name="confirm"/>.
    /// </param>
    /// <param name="action">The call to Booking.</param>
    /// <returns>The call's result, or, without <paramref name="confirm"/>, what the call would do.</returns>
    public static async Task<CallToolResult> RunAsync(
        string toolName, Guid classSessionId, bool confirm, Func<Task<ClassSession?>> findClassSession, Func<Task<CallToolResult>> action)
    {
        ArgumentException.ThrowIfNullOrEmpty(toolName);
        ArgumentNullException.ThrowIfNull(findClassSession);
        ArgumentNullException.ThrowIfNull(action);
        if (confirm)
        {
            return await action().ConfigureAwait(false);
        }

        ClassSession? classSession = await FindAsync(findClassSession).ConfigureAwait(false);
        WouldDo wouldDo;
        if (classSession is null)
        {
            wouldDo = new WouldDo(toolName, classSessionId, null, null, null, Confirmed: false, $"Nothing was sent. Ask the member to confirm, then call {toolName} again with confirm: true.");
        }
        else
        {
            wouldDo = Naming(toolName, classSession);
        }

        return new CallToolResult { Content = [new TextContentBlock { Text = JsonSerializer.Serialize(wouldDo, JsonSerializerOptions.Web) }] };
    }

    // The class session as the member knows it. Without it, the answer still says what would be done, with the id only: with
    // confirm: true Booking says whether there is such a class session
    private static async Task<ClassSession?> FindAsync(Func<Task<ClassSession?>> findClassSession)
    {
        try
        {
            return await findClassSession().ConfigureAwait(false);
        }
        catch (BookingUnavailableException)
        {
            return null;
        }
    }

    private static WouldDo Naming(string toolName, ClassSession classSession)
    {
        string startTime = TimeZoneInfo.ConvertTime(classSession.StartTime, DanishTimeZone).ToString("dd.MM.yyyy 'kl.' HH:mm", CultureInfo.InvariantCulture);
        string named = $"{classSession.ClassTypeName}, {classSession.CenterName}, {startTime}";
        return new WouldDo(
            toolName,
            classSession.Id,
            classSession.ClassTypeName,
            classSession.CenterName,
            startTime,
            Confirmed: false,
            $"Nothing was sent. Ask the member to confirm {named}, then call {toolName} again with confirm: true.");
    }

    private sealed record WouldDo(string Tool, Guid ClassSessionId, string? ClassTypeName, string? CenterName, string? StartTime, bool Confirmed, string Message);
}
