using System.Text.Json;

namespace MemberPortal.Web.Clients.Booking;

/// <inheritdoc />
/// <param name="http">The client with the gateway's address and the member's token.</param>
public sealed class OtherMembersClient(HttpClient http) : IOtherMembersClient
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<Guid>> GetOtherMembersAsync(Guid classSessionId, CancellationToken cancellationToken)
    {
        var path = new Uri($"api/booking/class-sessions/{classSessionId}/reservations/others", UriKind.Relative);
        try
        {
            OtherMembersResponse? others = await http.GetFromJsonAsync<OtherMembersResponse>(path, cancellationToken).ConfigureAwait(false);
            return others?.MemberIds ?? throw new BookingUnavailableException("Booking's answer has no member ids.");
        }
        catch (HttpRequestException exception)
        {
            // No connection, or an error status (GetFromJsonAsync checks it)
            throw new BookingUnavailableException("Booking can't be reached, or answered an error.", exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            // HttpClient's timeout. The caller's own cancellation passes on untouched
            throw new BookingUnavailableException("Booking didn't answer in time.", exception);
        }
        catch (JsonException exception)
        {
            throw new BookingUnavailableException("Booking's answer isn't the other members.", exception);
        }
    }
}
