using System.Net;
using System.Net.Http.Headers;
using IdentityService.Application;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace IdentityService.Clients;

/// <summary>
/// Membership's <c>GET members/me</c> with the caller's token (#1101), over a typed client with the standard resilience
/// handler. Only the status code is read: 200 has a membership, 404 has none, and every other answer or failure is
/// <see cref="MembershipAnswer.Unavailable"/>, never an exception.
/// </summary>
/// <param name="http">A client with Membership's base address, from <c>IHttpClientFactory</c>.</param>
public sealed class MembershipClient(HttpClient http) : IMembershipClient
{
    /// <summary>The configuration key of Membership's address.</summary>
    public const string BaseUrlConfigurationKey = "Membership:BaseUrl";

    /// <inheritdoc />
    public async Task<MembershipAnswer> FindMembershipAsync(string bearerToken, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("members/me", UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
        try
        {
            using HttpResponseMessage response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            return response.StatusCode switch
            {
                HttpStatusCode.OK => MembershipAnswer.HasMembership,
                HttpStatusCode.NotFound => MembershipAnswer.NoMembership,
                _ => MembershipAnswer.Unavailable,
            };
        }
        catch (HttpRequestException)
        {
            // No connection to Membership
            return MembershipAnswer.Unavailable;
        }
        catch (BrokenCircuitException)
        {
            // The circuit is open after too many failures, so Membership isn't asked at all
            return MembershipAnswer.Unavailable;
        }
        catch (TimeoutRejectedException)
        {
            // The resilience handler's time-out; the caller's own cancellation is passed on
            return MembershipAnswer.Unavailable;
        }
    }
}
