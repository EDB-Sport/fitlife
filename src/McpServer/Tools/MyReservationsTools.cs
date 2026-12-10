using System.ComponentModel;
using System.Text.Json;
using FitLife.Authentication;
using McpServer.Booking;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace McpServer.Tools;

/// <summary>
/// The member's own reservations as an MCP tool (#704), behind the <see cref="ScopeGate"/>. It reads nothing itself: it sends the
/// caller's <c>Authorization</c> header unchanged to Booking, which says who the member is and whether the account is one (PA3, #369).
/// It takes no member or account id, and stores no token.
/// </summary>
/// <param name="booking">Asks Booking with the caller's token.</param>
/// <param name="http">The current request to <c>/mcp</c>, for its <c>Authorization</c> header (the server is stateless).</param>
/// <param name="logger">Logs why Booking couldn't answer; never the header (TEAM003).</param>
[McpServerToolType]
public sealed class MyReservationsTools(IBookingClient booking, IHttpContextAccessor http, ILogger<MyReservationsTools> logger)
{
    private const string Scope = FitLifeScopes.ReadReservations;

    /// <summary>Lists the logged-in member's upcoming reservations and waitlist entries, as Booking answers them.</summary>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>
    /// <c>reservations</c> and <c>waitlistEntries</c> as JSON; or a tool error with a <c>code</c> and one sentence: never an
    /// exception's text or stack trace.
    /// </returns>
    [McpServerTool(Name = "list_my_reservations")]
    [Description("Lists the logged-in member's upcoming reservations and waitlist entries, with the position on each waitlist. Needs the member's login; only a member can use it.")]
    [McpMeta("scope", Scope)]
    public async Task<CallToolResult> ListMyReservations(CancellationToken cancellationToken = default)
    {
        string? authorization = http.HttpContext?.Request.Headers.Authorization;
        if (ScopeGate.Refusal(Scope, authorization) is { } refusal)
        {
            return refusal;
        }

        BookingAnswer<MyReservations> answer;
        try
        {
            answer = await booking.GetMyReservationsAsync(authorization, cancellationToken).ConfigureAwait(false);
        }
        catch (BookingUnavailableException exception)
        {
            if (logger.IsEnabled(LogLevel.Warning))
            {
                logger.LogWarning(exception, "Booking couldn't give the member's reservations");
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
