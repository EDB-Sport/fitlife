using System.ComponentModel;
using FitLife.Authentication;
using McpServer.Booking;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace McpServer.Tools;

/// <summary>
/// leave_waitlist (#705): takes the logged-in member off a class session's waitlist, behind the <see cref="ScopeGate"/> and the <see cref="ConfirmationGate"/>. It sends the
/// caller's <c>Authorization</c> header unchanged; Booking says who the member is and whether they are on it (PA3, #369).
/// </summary>
/// <param name="booking">Asks Booking with the caller's token.</param>
/// <param name="http">The current request to <c>/mcp</c>, for its <c>Authorization</c> header (the server is stateless).</param>
/// <param name="logger">Logs why Booking couldn't answer; never the header (TEAM003).</param>
[McpServerToolType]
public sealed class LeaveWaitlistTool(IBookingClient booking, IHttpContextAccessor http, ILogger<LeaveWaitlistTool> logger)
{
    private const string Name = "leave_waitlist";

    private const string Scope = FitLifeScopes.WriteReservations;

    /// <summary>Takes the member off the class session's waitlist, once the member confirmed.</summary>
    /// <param name="classSessionId">The class session.</param>
    /// <param name="confirm">Whether to do it; without it, the answer only says what it would do.</param>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>That it is done, what it would do, or a tool error with Booking's <c>code</c> and one sentence.</returns>
    [McpServerTool(Name = Name)]
    [McpMeta("scope", Scope)]
    [Description("Takes the logged-in member off the waitlist of a class session. Nothing is sent until it is called with confirm: true; without it, it says what it would do and names the class session (class type, centre, start in Danish time), so the member can confirm it. Needs the member's login; only a member can use it.")]
    public Task<CallToolResult> LeaveWaitlist(
        [Description("The class session's id, from list_class_sessions.")] Guid classSessionId,
        [Description("true to leave the waitlist; leave it out to see what it would do.")] bool confirm = false,
        CancellationToken cancellationToken = default)
    {
        string? authorization = http.HttpContext?.Request.Headers.Authorization;
        if (ScopeGate.Refusal(Scope, authorization) is { } refusal)
        {
            return Task.FromResult(refusal);
        }

        return ConfirmationGate.RunAsync(Name, classSessionId, confirm, () => booking.GetClassSessionAsync(classSessionId, cancellationToken), () =>
            MemberToolCall.RunAsync(Name, () => booking.LeaveWaitlistAsync(classSessionId, authorization, cancellationToken), logger));
    }
}
