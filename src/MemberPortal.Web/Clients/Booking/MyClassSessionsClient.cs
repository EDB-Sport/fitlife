using System.Text.Json;

namespace MemberPortal.Web.Clients.Booking;

/// <inheritdoc />
/// <param name="http">The client with the gateway's address and the Træner's token.</param>
public sealed class MyClassSessionsClient(HttpClient http) : IMyClassSessionsClient
{
    private static readonly Uri MinePath = new("api/booking/class-sessions/mine", UriKind.Relative);

    /// <inheritdoc />
    public async Task<IReadOnlyList<MyClassSessionResponse>> GetMyClassSessionsAsync(CancellationToken cancellationToken)
    {
        try
        {
            MyClassSessionResponse[]? mine = await http.GetFromJsonAsync<MyClassSessionResponse[]>(MinePath, cancellationToken).ConfigureAwait(false);
            if (mine is null || mine.Any(led => led.ClassSession is null || led.Participants is null))
            {
                throw new BookingUnavailableException("Booking's answer isn't the Træner's class sessions.");
            }

            return mine;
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
            throw new BookingUnavailableException("Booking's answer isn't a list of class sessions.", exception);
        }
    }
}
