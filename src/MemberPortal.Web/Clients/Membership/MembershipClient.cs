using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace MemberPortal.Web.Clients.Membership;

/// <summary>
/// Membership's <c>POST members</c>, reached through the gateway's route <c>api/membership</c>, over a typed client.
/// A 201 is read for the membership's status, a 409 with <c>code</c> <c>AccountIsAlreadyAMember</c> is already a member (#542); every other failure becomes a <see cref="MembershipUnavailableException"/>.
/// </summary>
/// <param name="http">A client with the gateway's base address and the <see cref="BearerTokenHandler"/>, from <c>IHttpClientFactory</c>.</param>
public sealed class MembershipClient(HttpClient http) : IMembershipClient
{
    private const string MembersPath = "api/membership/members";

    private const string ByAccountPath = "api/membership/members/by-account/";

    private const string NamesPath = "api/membership/members/names";

    // 50 ids of 36 characters keep the address under 3,000 characters, far from any server's limit
    private const int NamesPerCall = 50;

    private const string MyMembershipPath = "api/membership/members/me";

    private const string FirstFeePath = "api/membership/members/first-fee";

    // The payment mock's declined example (tests/postman/mocks/payment-provider.mock.postman_collection.json) and the header
    // it is picked by; Membership forwards the header only in compose (#901)
    private const string MockResponseNameHeader = "x-mock-response-name";

    private const string DeclinedChargeExample = "charge-declined";

    private const string AccountIsAlreadyAMemberCode = "AccountIsAlreadyAMember";

    private const string EndedMembershipOwesFeeCode = "EndedMembershipOwesFee";

    private const string PaymentPath = "api/membership/members/me/payment";

    private const string PausePath = "api/membership/members/me/pause";

    private const string CancellationPath = "api/membership/members/me/cancellation";

    // MembershipStatus.PaymentMissing in contracts/openapi/membershipservice.json
    private const string PaymentMissing = "PaymentMissing";

    /// <inheritdoc />
    public Task<JoinMembershipAnswer> JoinAsync(string? accessToken, string? name, CancellationToken cancellationToken)
    {
        return JoinAsync(accessToken, name, mockResponseName: null, cancellationToken);
    }

    /// <inheritdoc />
    public Task<JoinMembershipAnswer> JoinWithDeclinedChargeAsync(string? accessToken, string? name, CancellationToken cancellationToken)
    {
        return JoinAsync(accessToken, name, DeclinedChargeExample, cancellationToken);
    }

    private async Task<JoinMembershipAnswer> JoinAsync(string? accessToken, string? name, string? mockResponseName, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = JoinMessage(accessToken, name, mockResponseName);
        try
        {
            using HttpResponseMessage response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.Conflict)
            {
                string? code = await ProblemDetailsReader.ReadCodeAsync(response, cancellationToken).ConfigureAwait(false);
                if (string.Equals(code, AccountIsAlreadyAMemberCode, StringComparison.Ordinal))
                {
                    return JoinMembershipAnswer.AlreadyAMember;
                }

                if (string.Equals(code, EndedMembershipOwesFeeCode, StringComparison.Ordinal))
                {
                    return JoinMembershipAnswer.EndedMembershipOwesFee;
                }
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

    // POST members with the fresh token, if any (else the bearer handler adds the cookie's), and the mock's example, if any
    private static HttpRequestMessage JoinMessage(string? accessToken, string? name, string? mockResponseName)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, new Uri(MembersPath, UriKind.Relative)) { Content = JsonContent.Create(new JoinRequest(name)) };
        if (accessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        if (mockResponseName is not null)
        {
            request.Headers.Add(MockResponseNameHeader, mockResponseName);
        }

        return request;
    }

    /// <inheritdoc />
    public async Task<FirstFeeResponse?> GetFirstFeeAsync(CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await http.GetAsync(new Uri(FirstFeePath, UriKind.Relative), cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            return await response.Content.ReadFromJsonAsync<FirstFeeResponse>(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is JsonException or HttpRequestException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // Only a sentence on /bliv-medlem depends on it: the form works without
            return null;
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
    public async Task<IReadOnlyDictionary<Guid, string>> GetNamesAsync(IReadOnlyCollection<Guid> memberIds, CancellationToken cancellationToken)
    {
        var names = new Dictionary<Guid, string>();
        foreach (Guid[] ids in memberIds.Distinct().Chunk(NamesPerCall))
        {
            foreach (MemberNameResponse member in await GetNamesOfAsync(ids, cancellationToken).ConfigureAwait(false))
            {
                names[member.MemberId] = member.Name;
            }
        }

        return names;
    }

    private async Task<IReadOnlyList<MemberNameResponse>> GetNamesOfAsync(Guid[] memberIds, CancellationToken cancellationToken)
    {
        string query = string.Join('&', memberIds.Select(id => $"memberId={id}"));
        try
        {
            using HttpResponseMessage response = await http.GetAsync(new Uri($"{NamesPath}?{query}", UriKind.Relative), cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<IReadOnlyList<MemberNameResponse>>(cancellationToken).ConfigureAwait(false)
                ?? throw new MembershipUnavailableException("Membership answered no names.");
        }
        catch (JsonException exception)
        {
            throw new MembershipUnavailableException("Membership answered a body that isn't names.", exception);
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
    public async Task<Guid?> GetMemberIdAsync(Guid accountId, CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await http.GetAsync(new Uri(ByAccountPath + accountId, UriKind.Relative), cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                // The account has not joined (contracts/openapi/membershipservice.json)
                return null;
            }

            response.EnsureSuccessStatusCode();
            MemberResponse member = await response.Content.ReadFromJsonAsync<MemberResponse>(cancellationToken).ConfigureAwait(false)
                ?? throw new MembershipUnavailableException("Membership answered no member.");
            return member.MemberId;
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
    public async Task<ClientResult<MyMembershipResponse>> PayAsync(CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await http.PostAsync(new Uri(PaymentPath, UriKind.Relative), content: null, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.NotFound)
            {
                // A 404: the account has not joined, so there is nothing to pay and no code
                return await ProblemAsync<MyMembershipResponse>(response, cancellationToken).ConfigureAwait(false);
            }

            response.EnsureSuccessStatusCode();
            MyMembershipResponse membership = await response.Content.ReadFromJsonAsync<MyMembershipResponse>(cancellationToken).ConfigureAwait(false)
                ?? throw new MembershipUnavailableException("Membership answered no membership.");
            return ClientResult.Ok(membership);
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
    public async Task<ClientResult<MyMembershipResponse>> PauseAsync(PauseRequest request, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Put, new Uri(PausePath, UriKind.Relative)) { Content = JsonContent.Create(request) };
        return await SendMembershipChangeAsync(message, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<ClientResult<MyMembershipResponse>> EndPauseAsync(CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Delete, new Uri(PausePath, UriKind.Relative));
        return await SendMembershipChangeAsync(message, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<ClientResult<MyMembershipResponse>> WithdrawCancellationAsync(CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Delete, new Uri(CancellationPath, UriKind.Relative));
        return await SendMembershipChangeAsync(message, cancellationToken).ConfigureAwait(false);
    }

    // The pause calls and taking a cancellation back answer the same way: 200 with the membership, 409 with a code, 400 or 404 without one
    private async Task<ClientResult<MyMembershipResponse>> SendMembershipChangeAsync(HttpRequestMessage message, CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await http.SendAsync(message, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.NotFound or HttpStatusCode.BadRequest)
            {
                // A 400 or a 404 (a date Membership couldn't read, or not a member) has no code: the page shows the generic sentence
                return await ProblemAsync<MyMembershipResponse>(response, cancellationToken).ConfigureAwait(false);
            }

            response.EnsureSuccessStatusCode();
            MyMembershipResponse membership = await response.Content.ReadFromJsonAsync<MyMembershipResponse>(cancellationToken).ConfigureAwait(false)
                ?? throw new MembershipUnavailableException("Membership answered no membership.");
            return ClientResult.Ok(membership);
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
    public async Task<ClientResult<DateOnly>> CancelAsync(CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await http.PostAsync(new Uri(CancellationPath, UriKind.Relative), content: null, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.NotFound)
            {
                // A 404: the account has not joined, so there is nothing to cancel and no code
                return await ProblemAsync<DateOnly>(response, cancellationToken).ConfigureAwait(false);
            }

            response.EnsureSuccessStatusCode();
            MembershipCancellationResponse cancellation = await response.Content.ReadFromJsonAsync<MembershipCancellationResponse>(cancellationToken).ConfigureAwait(false)
                ?? throw new MembershipUnavailableException("Membership answered no last training day.");
            return ClientResult.Ok(cancellation.LastTrainingDay);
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

    // Membership's no, with its status and the problem details' code
    private static async Task<ClientResult<T>> ProblemAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        string code = await ProblemDetailsReader.ReadCodeAsync(response, cancellationToken).ConfigureAwait(false);
        return ClientResult.Problem<T>(response.StatusCode, code);
    }
}
