using McpServer.Booking;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace McpServer.Tools;

/// <summary>Placeholder until the red tests are green (#704).</summary>
/// <param name="booking">Asks Booking.</param>
/// <param name="http">The current request.</param>
/// <param name="logger">Logs.</param>
[McpServerToolType]
public sealed class MyReservationsTools(IBookingClient booking, IHttpContextAccessor http, ILogger<MyReservationsTools> logger)
{
    /// <summary>Not built yet.</summary>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>Nothing yet.</returns>
    public Task<CallToolResult> ListMyReservations(CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(booking);
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(logger);
        return Task.FromResult(new CallToolResult { Content = [new TextContentBlock { Text = "{}" }] });
    }
}
