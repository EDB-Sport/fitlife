using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;

namespace MemberPortal.Web.Clients.Membership;

/// <summary>
/// Membership's <c>POST members</c>, reached through the gateway's route <c>api/membership</c>, over a typed client.
/// A 201 is read for the membership's status, a 409 with <c>code</c> <c>AccountIsAlreadyAMember</c> is already a member (#542); every other failure becomes a <see cref="MembershipUnavailableException"/>.
/// </summary>
/// <param name="http">A client with the gateway's base address and the <see cref="BearerTokenHandler"/>, from <c>IHttpClientFactory</c>.</param>
public sealed class MembershipClient(HttpClient http) : IMembershipClient
{
    private const string MembersPath = "api/membership/members";

    private const string MyMembershipPath = "api/membership/members/me";

    private const string AccountIsAlreadyAMemberCode = "AccountIsAlreadyAMember";

    private const string PaymentPath = "api/membership/members/me/payment";

    private const string PausePath = "api/membership/members/me/pause";

    private const string CancellationPath = "api/membership/members/me/cancellation";

    // MembershipStatus.PaymentMissing in contracts/openapi/membershipservice.json
    private const string PaymentMissing = "PaymentMissing";

    /// <inheritdoc />
    public async Task<JoinMembershipAnswer> JoinAsync(string? accessToken, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(MembersPath, UriKind.Relative));
        if (accessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        try
        {
            using HttpResponseMessage response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.Conflict
                && await ProblemCode.HasCode(response, AccountIsAlreadyAMemberCode, cancellationToken).ConfigureAwait(false))
            {
                return JoinMembershipAnswer.AlreadyAMember;
            }

            response.EnsureSuccessStatusCode();
            MemberResponse? member = await response.Content.ReadFromJsonAsync<MemberResponse>(cancellationToken).ConfigureAwait(false);
            if (member is null)
            {
                throw new MembershipUnavailableException("Membership answered no member.");
            }

            if (string.Equals(member.MembershipStatus, PaymentMissing, StringComparison.Ordinal))
            {
                return JoinMembershipAnswer.PaymentMissing;
            }

            return JoinMembershipAnswer.Joined;
        }
        catch (JsonException exception)
        {
            throw new MembershipUnavailableException("Membership answered a body that isn't a member.", exception);
        }
        catch (HttpRequestException exception)
        {
            throw new MembershipUnavailableException("Membership can't be reached, or answered an error.", exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            // HttpClient's timeout. The caller's own cancellation passes on untouched
            throw new MembershipUnavailableException("Membership didn't answer in time.", exception);
        }
    }

    /// <inheritdoc />
    public async Task<MyMembershipResponse?> GetMyMembershipAsync(CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await http.GetAsync(new Uri(MyMembershipPath, UriKind.Relative), cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                // The account has not joined (contracts/openapi/membershipservice.json)
                return null;
            }

            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<MyMembershipResponse>(cancellationToken).ConfigureAwait(false)
                ?? throw new MembershipUnavailableException("Membership answered no membership.");
        }
        catch (JsonException exception)
        {
            throw new MembershipUnavailableException("Membership answered a body that isn't a membership.", exception);
        }
        catch (HttpRequestException exception)
        {
            throw new MembershipUnavailableException("Membership can't be reached, or answered an error.", exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            // HttpClient's timeout. The caller's own cancellation passes on untouched
            throw new MembershipUnavailableException("Membership didn't answer in time.", exception);
        }
    }

    /// <inheritdoc />
    public async Task<PaymentAnswer> PayAsync(CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await http.PostAsync(new Uri(PaymentPath, UriKind.Relative), content: null, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.Conflict)
            {
                return new PaymentAnswer(Membership: null, await RejectionCodeAsync(response, cancellationToken).ConfigureAwait(false));
            }

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                // The account has not joined: nothing the member can pay
                return new PaymentAnswer(Membership: null, RejectionCode: null);
            }

            response.EnsureSuccessStatusCode();
            MyMembershipResponse membership = await response.Content.ReadFromJsonAsync<MyMembershipResponse>(cancellationToken).ConfigureAwait(false)
                ?? throw new MembershipUnavailableException("Membership answered no membership.");
            return new PaymentAnswer(membership, RejectionCode: null);
        }
        catch (JsonException exception)
        {
            throw new MembershipUnavailableException("Membership answered a body that isn't a membership.", exception);
        }
        catch (HttpRequestException exception)
        {
            throw new MembershipUnavailableException("Membership can't be reached, or answered an error.", exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            // HttpClient's timeout. The caller's own cancellation passes on untouched
            throw new MembershipUnavailableException("Membership didn't answer in time.", exception);
        }
    }

    /// <inheritdoc />
    public async Task<PauseAnswer> PauseAsync(PauseRequest request, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Put, new Uri(PausePath, UriKind.Relative)) { Content = JsonContent.Create(request) };
        return await SendPauseAsync(message, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<PauseAnswer> EndPauseAsync(CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Delete, new Uri(PausePath, UriKind.Relative));
        return await SendPauseAsync(message, cancellationToken).ConfigureAwait(false);
    }

    // Both pause calls answer the same way: 200 with the membership, 409 with a code, 400 or 404 without one
    private async Task<PauseAnswer> SendPauseAsync(HttpRequestMessage message, CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await http.SendAsync(message, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.Conflict)
            {
                return new PauseAnswer(Membership: null, await RejectionCodeAsync(response, cancellationToken).ConfigureAwait(false));
            }

            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest)
            {
                // Not a member, or a date Membership couldn't read: no code, so the page shows the generic sentence
                return new PauseAnswer(Membership: null, RejectionCode: null);
            }

            response.EnsureSuccessStatusCode();
            MyMembershipResponse membership = await response.Content.ReadFromJsonAsync<MyMembershipResponse>(cancellationToken).ConfigureAwait(false)
                ?? throw new MembershipUnavailableException("Membership answered no membership.");
            return new PauseAnswer(membership, RejectionCode: null);
        }
        catch (JsonException exception)
        {
            throw new MembershipUnavailableException("Membership answered a body that isn't a membership.", exception);
        }
        catch (HttpRequestException exception)
        {
            throw new MembershipUnavailableException("Membership can't be reached, or answered an error.", exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            // HttpClient's timeout. The caller's own cancellation passes on untouched
            throw new MembershipUnavailableException("Membership didn't answer in time.", exception);
        }
    }

    /// <inheritdoc />
    public async Task<CancellationAnswer> CancelAsync(CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await http.PostAsync(new Uri(CancellationPath, UriKind.Relative), content: null, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.Conflict)
            {
                return new CancellationAnswer(LastTrainingDay: null, await RejectionCodeAsync(response, cancellationToken).ConfigureAwait(false));
            }

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                // The account has not joined: nothing the member can cancel
                return new CancellationAnswer(LastTrainingDay: null, RejectionCode: null);
            }

            response.EnsureSuccessStatusCode();
            MembershipCancellationResponse cancellation = await response.Content.ReadFromJsonAsync<MembershipCancellationResponse>(cancellationToken).ConfigureAwait(false)
                ?? throw new MembershipUnavailableException("Membership answered no last training day.");
            return new CancellationAnswer(cancellation.LastTrainingDay, RejectionCode: null);
        }
        catch (JsonException exception)
        {
            throw new MembershipUnavailableException("Membership answered a body that isn't a cancellation.", exception);
        }
        catch (HttpRequestException exception)
        {
            throw new MembershipUnavailableException("Membership can't be reached, or answered an error.", exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            // HttpClient's timeout. The caller's own cancellation passes on untouched
            throw new MembershipUnavailableException("Membership didn't answer in time.", exception);
        }
    }

    // The problem details' "code" extension (Membership's MemberEndpoints), or null when the body has none
    private static async Task<string?> RejectionCodeAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            ProblemDetails? problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(cancellationToken).ConfigureAwait(false);
            if (problem is not null && problem.Extensions.TryGetValue("code", out object? code) && code is JsonElement { ValueKind: JsonValueKind.String } text)
            {
                return text.GetString();
            }

            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
