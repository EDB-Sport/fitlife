using System.Net;
using System.Text.Json;

namespace MemberPortal.Web.Clients.Identity;

/// <summary>
/// Identity's <c>POST accounts</c>, <c>POST tokens</c>, <c>PUT accounts/me/roles/medlem</c> after joining (#1101), and for the Admin <c>GET accounts</c> and <c>PUT</c>/<c>DELETE accounts/{id}/roles/traener</c>,
/// reached through the gateway's route <c>api/identity</c>, over a typed client. A 401 on log-in is no token, a 400 or a 409 <c>EmailAlreadyTaken</c>
/// is an answer about the new account, and a 409 on taking Træner is the account's only role; every other failure becomes an <see cref="IdentityUnavailableException"/>.
/// </summary>
/// <param name="http">A client with the gateway's base address, from <c>IHttpClientFactory</c>.</param>
public sealed class IdentityClient(HttpClient http) : IIdentityClient
{
    /// <summary>The configuration key of the gateway's address.</summary>
    public const string BaseUrlConfigurationKey = "Gateway:BaseUrl";

    private const string TokensPath = "api/identity/tokens";

    private const string AccountsPath = "api/identity/accounts";

    private const string EmailAlreadyTakenCode = "EmailAlreadyTaken";

    private const string LastRoleKeptCode = "LastRoleKept";

    private const string NoMembershipCode = "NoMembership";

    private const string MyMedlemRolePath = AccountsPath + "/me/roles/medlem";

    /// <inheritdoc />
    public async Task<CreateAccountAnswer> CreateAccountAsync(CreateAccountRequest request, CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await http.PostAsJsonAsync(new Uri(AccountsPath, UriKind.Relative), request, cancellationToken).ConfigureAwait(false);
            switch (response.StatusCode)
            {
                case HttpStatusCode.BadRequest:
                    return CreateAccountAnswer.Rejected;
                case HttpStatusCode.Conflict when string.Equals(await ProblemDetailsReader.ReadCodeAsync(response, cancellationToken).ConfigureAwait(false), EmailAlreadyTakenCode, StringComparison.Ordinal):
                    return CreateAccountAnswer.EmailAlreadyTaken;
                default:
                    response.EnsureSuccessStatusCode();
                    return CreateAccountAnswer.Created;
            }
        }
        catch (HttpRequestException exception)
        {
            throw new IdentityUnavailableException("Identity can't be reached, or answered an error.", exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new IdentityUnavailableException("Identity didn't answer in time.", exception);
        }
        catch (IOException exception)
        {
            throw new IdentityUnavailableException("The connection to Identity ended before the answer was read.", exception);
        }
    }

    /// <inheritdoc />
    public async Task<TokenResponse?> LogInAsync(LogInRequest request, CancellationToken cancellationToken)
    {
        TokenResponse? token;
        try
        {
            using HttpResponseMessage response = await http.PostAsJsonAsync(new Uri(TokensPath, UriKind.Relative), request, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                return null;
            }

            response.EnsureSuccessStatusCode();
            token = await response.Content.ReadFromJsonAsync<TokenResponse>(cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException exception)
        {
            // No connection, or an error status other than 401
            throw new IdentityUnavailableException("Identity can't be reached, or answered an error.", exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            // HttpClient's timeout. The caller's own cancellation passes on untouched
            throw new IdentityUnavailableException("Identity didn't answer in time.", exception);
        }
        catch (IOException exception)
        {
            // The connection ended in the middle of the body (HttpIOException is an IOException)
            throw new IdentityUnavailableException("The connection to Identity ended before the answer was read.", exception);
        }
        catch (JsonException exception)
        {
            throw new IdentityUnavailableException("Identity's answer can't be read.", exception);
        }

        return token ?? throw new IdentityUnavailableException("Identity's answer is empty.");
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<AccountResponse>> GetAccountsAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<AccountResponse>? accounts = await CallAsync(
            async () =>
            {
                using HttpResponseMessage response = await http.GetAsync(new Uri(AccountsPath, UriKind.Relative), cancellationToken).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadFromJsonAsync<List<AccountResponse>>(cancellationToken).ConfigureAwait(false);
            },
            cancellationToken).ConfigureAwait(false);
        return accounts ?? throw new IdentityUnavailableException("Identity's answer is empty.");
    }

    /// <inheritdoc />
    public Task GiveTraenerAsync(Guid accountId, CancellationToken cancellationToken)
    {
        return CallAsync(
            async () =>
            {
                using HttpResponseMessage response = await http.PutAsync(TraenerRole(accountId), content: null, cancellationToken).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
                return true;
            },
            cancellationToken);
    }

    /// <inheritdoc />
    public Task<TakeTraenerAnswer> TakeTraenerAsync(Guid accountId, CancellationToken cancellationToken)
    {
        return CallAsync(
            async () =>
            {
                using HttpResponseMessage response = await http.DeleteAsync(TraenerRole(accountId), cancellationToken).ConfigureAwait(false);
                if (response.StatusCode == HttpStatusCode.Conflict
                    && string.Equals(await ProblemDetailsReader.ReadCodeAsync(response, cancellationToken).ConfigureAwait(false), LastRoleKeptCode, StringComparison.Ordinal))
                {
                    // Identity's 409 with the code LastRoleKept (contracts/openapi/identityservice.json, #860)
                    return TakeTraenerAnswer.OnlyRole;
                }

                response.EnsureSuccessStatusCode();
                return TakeTraenerAnswer.Taken;
            },
            cancellationToken);
    }

    /// <inheritdoc />
    public Task<TokenResponse?> GiveMyMedlemRoleAsync(CancellationToken cancellationToken)
    {
        return CallAsync(
            async () =>
            {
                using HttpResponseMessage response = await http.PutAsync(new Uri(MyMedlemRolePath, UriKind.Relative), content: null, cancellationToken).ConfigureAwait(false);
                if (response.StatusCode == HttpStatusCode.Conflict
                    && string.Equals(await ProblemDetailsReader.ReadCodeAsync(response, cancellationToken).ConfigureAwait(false), NoMembershipCode, StringComparison.Ordinal))
                {
                    // Identity's 409 NoMembership (contracts/openapi/identityservice.json, #1101)
                    return null;
                }

                response.EnsureSuccessStatusCode();
                return await response.Content.ReadFromJsonAsync<TokenResponse>(cancellationToken).ConfigureAwait(false)
                    ?? throw new JsonException("Identity answered no token.");
            },
            cancellationToken);
    }

    private static Uri TraenerRole(Guid accountId)
    {
        return new Uri($"{AccountsPath}/{accountId}/roles/traener", UriKind.Relative);
    }

    // One call to Identity, its failures as IdentityUnavailableException; the caller's own cancellation passes on untouched
    private static async Task<T> CallAsync<T>(Func<Task<T>> call, CancellationToken cancellationToken)
    {
        try
        {
            return await call().ConfigureAwait(false);
        }
        catch (HttpRequestException exception)
        {
            throw new IdentityUnavailableException("Identity can't be reached, or answered an error.", exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new IdentityUnavailableException("Identity didn't answer in time.", exception);
        }
        catch (IOException exception)
        {
            throw new IdentityUnavailableException("The connection to Identity ended before the answer was read.", exception);
        }
        catch (JsonException exception)
        {
            throw new IdentityUnavailableException("Identity's answer can't be read.", exception);
        }
    }
}
