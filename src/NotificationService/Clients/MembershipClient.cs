using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace NotificationService.Clients;

/// <summary>
/// Membership's lookup by account id (<c>GET members/by-account/{accountId}</c>), over a typed client with the standard
/// resilience handler (#256). Every failure becomes <see cref="MembershipLookup.Unavailable"/>, never an exception.
/// </summary>
/// <param name="http">A client with Membership's base address, from <c>IHttpClientFactory</c>.</param>
public sealed class MembershipClient(HttpClient http) : IMembershipClient
{
    /// <summary>The configuration key of Membership's address.</summary>
    public const string BaseUrlConfigurationKey = "Membership:BaseUrl";

    // A missing or null field is an answer Notification can't read, not a default value: no member Guid.Empty (#607)
    private static readonly JsonSerializerOptions AnswerOptions = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    /// <inheritdoc />
    public async Task<MembershipLookup> FindMemberAsync(Guid accountId, string bearerToken, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri($"members/by-account/{accountId}", UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
        try
        {
            using HttpResponseMessage response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return MembershipLookup.NotAMember;
            }

            if (response.StatusCode != HttpStatusCode.OK)
            {
                return MembershipLookup.Unavailable;
            }

            MemberResponse? member = await response.Content.ReadFromJsonAsync<MemberResponse>(AnswerOptions, cancellationToken).ConfigureAwait(false);
            if (member is null)
            {
                return MembershipLookup.Unavailable;
            }

            return MembershipLookup.Found(member.MemberId);
        }
        catch (HttpRequestException)
        {
            // No connection to Membership
            return MembershipLookup.Unavailable;
        }
        catch (BrokenCircuitException)
        {
            // The circuit is open after too many failures, so Membership isn't asked at all
            return MembershipLookup.Unavailable;
        }
        catch (TimeoutRejectedException)
        {
            // The resilience handler's time-out. The caller's own cancellation is passed on
            return MembershipLookup.Unavailable;
        }
        catch (JsonException)
        {
            // An answer we can't read
            return MembershipLookup.Unavailable;
        }
    }

    /// <summary>The fields of Membership's answer that Notification reads.</summary>
    /// <param name="MemberId">The member id.</param>
    private sealed record MemberResponse(Guid MemberId);
}
