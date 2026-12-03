using System.Net;
using System.Text.Json;

namespace MemberPortal.Web.Clients.Membership;

/// <inheritdoc />
/// <param name="http">The client with the gateway's address and the member's token.</param>
public sealed class NameVisibilityClient(HttpClient http) : INameVisibilityClient
{
    private const string FirstNamesPath = "api/membership/members/first-names";

    // 50 ids of 36 characters keep the address under 3,000 characters, as in MembershipClient
    private const int MembersPerCall = 50;

    private static readonly Uri ChoicePath = new("api/membership/members/me/name-visibility", UriKind.Relative);

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> GetFirstNamesAsync(IReadOnlyCollection<Guid> memberIds, CancellationToken cancellationToken)
    {
        var names = new List<string>();
        foreach (Guid[] ids in memberIds.Chunk(MembersPerCall))
        {
            names.AddRange(await GetFirstNamesOfAsync(ids, cancellationToken).ConfigureAwait(false));
        }

        return names;
    }

    private async Task<string[]> GetFirstNamesOfAsync(Guid[] memberIds, CancellationToken cancellationToken)
    {
        string query = string.Join('&', memberIds.Select(id => $"memberId={id}"));
        try
        {
            return await http.GetFromJsonAsync<string[]>(new Uri($"{FirstNamesPath}?{query}", UriKind.Relative), cancellationToken).ConfigureAwait(false)
                ?? throw new MembershipUnavailableException("Membership answered no first names.");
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
        catch (JsonException exception)
        {
            throw new MembershipUnavailableException("Membership answered a body that isn't first names.", exception);
        }
    }

    /// <inheritdoc />
    public async Task<ClientResult<int?>> ChooseAsync(bool visible, CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await http.PutAsJsonAsync(ChoicePath, new NameVisibilityRequest(visible), cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                // The account has not joined (contracts/openapi/membershipservice.json)
                return ClientResult.Problem<int?>(HttpStatusCode.NotFound, string.Empty);
            }

            response.EnsureSuccessStatusCode();
            return ClientResult.Ok<int?>(null);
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
}
