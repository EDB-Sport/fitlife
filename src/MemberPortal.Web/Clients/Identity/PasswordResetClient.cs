using System.Net;
using System.Net.Http.Json;

namespace MemberPortal.Web.Clients.Identity;

/// <inheritdoc />
/// <param name="http">The client with the gateway's address. It sends no token: the person isn't logged in.</param>
public sealed class PasswordResetClient(HttpClient http) : IPasswordResetClient
{
    private static readonly Uri LinkPath = new("api/identity/password-reset", UriKind.Relative);

    private static readonly Uri ConfirmPath = new("api/identity/password-reset/confirm", UriKind.Relative);

    /// <inheritdoc />
    public async Task RequestLinkAsync(PasswordResetLinkRequest request, CancellationToken cancellationToken)
    {
        await SendAsync(
            async () =>
            {
                using HttpResponseMessage response = await http.PostAsJsonAsync(LinkPath, request, cancellationToken).ConfigureAwait(false);
                if (response.StatusCode != HttpStatusCode.Accepted)
                {
                    throw new IdentityUnavailableException($"Identity answered {(int)response.StatusCode} to a Glemt adgangskode request.");
                }

                return true;
            },
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<ResetPasswordAnswer> ResetAsync(ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        return await SendAsync(
            async () =>
            {
                using HttpResponseMessage response = await http.PostAsJsonAsync(ConfirmPath, request, cancellationToken).ConfigureAwait(false);
                if (response.StatusCode == HttpStatusCode.NoContent)
                {
                    return ResetPasswordAnswer.PasswordReset;
                }

                ResetPasswordAnswer? rejection = null;
                if (response.StatusCode == HttpStatusCode.BadRequest)
                {
                    rejection = Rejection(await ProblemDetailsReader.ReadCodeAsync(response, cancellationToken).ConfigureAwait(false));
                }

                return rejection ?? throw new IdentityUnavailableException($"Identity answered {(int)response.StatusCode} to a new password from a Nulstillingslink.");
            },
            cancellationToken).ConfigureAwait(false);
    }

    // Identity's code on a 400 from the confirm endpoint; null for a 400 without one, such as a missing field
    private static ResetPasswordAnswer? Rejection(string code)
    {
        return code switch
        {
            nameof(ResetPasswordAnswer.UnknownLink) => ResetPasswordAnswer.UnknownLink,
            nameof(ResetPasswordAnswer.LinkAlreadyUsed) => ResetPasswordAnswer.LinkAlreadyUsed,
            nameof(ResetPasswordAnswer.LinkExpired) => ResetPasswordAnswer.LinkExpired,
            nameof(ResetPasswordAnswer.PasswordTooShort) => ResetPasswordAnswer.PasswordTooShort,
            _ => null,
        };
    }

    // Every failure to reach Identity, or to read its answer, is an IdentityUnavailableException; the caller's own cancellation passes on
    private static async Task<T> SendAsync<T>(Func<Task<T>> send, CancellationToken cancellationToken)
    {
        try
        {
            return await send().ConfigureAwait(false);
        }
        catch (HttpRequestException exception)
        {
            throw new IdentityUnavailableException("Identity can't be reached.", exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            // HttpClient's timeout
            throw new IdentityUnavailableException("Identity didn't answer in time.", exception);
        }
        catch (IOException exception)
        {
            throw new IdentityUnavailableException("The connection to Identity ended before the answer was read.", exception);
        }
    }
}
