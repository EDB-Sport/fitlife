using System.Net;

namespace MemberPortal.Web.Clients.Identity;

/// <inheritdoc />
/// <param name="http">The client with the gateway's address and the logged-in person's token.</param>
public sealed class AccountPasswordClient(HttpClient http) : IAccountPasswordClient
{
    private const string WrongPasswordCode = "WrongPassword";

    private static readonly Uri MyPasswordPath = new("api/identity/accounts/me/password", UriKind.Relative);

    /// <inheritdoc />
    public async Task<ChangePasswordAnswer> ChangeAsync(ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await http.PutAsJsonAsync(MyPasswordPath, request, cancellationToken).ConfigureAwait(false);
            switch (response.StatusCode)
            {
                case HttpStatusCode.BadRequest:
                    return ChangePasswordAnswer.Rejected;
                case HttpStatusCode.Conflict when string.Equals(await ProblemDetailsReader.ReadCodeAsync(response, cancellationToken).ConfigureAwait(false), WrongPasswordCode, StringComparison.Ordinal):
                    return ChangePasswordAnswer.WrongPassword;
                default:
                    response.EnsureSuccessStatusCode();
                    return ChangePasswordAnswer.Changed;
            }
        }
        catch (HttpRequestException exception)
        {
            throw new IdentityUnavailableException("Identity can't be reached, or answered an error.", exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            // HttpClient's timeout. The caller's own cancellation passes on untouched
            throw new IdentityUnavailableException("Identity didn't answer in time.", exception);
        }
        catch (IOException exception)
        {
            throw new IdentityUnavailableException("The connection to Identity ended before the answer was read.", exception);
        }
    }
}
