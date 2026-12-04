using System.Net;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Membership;

namespace MemberPortal.Web.Tests;

/// <summary>Membership in front of the portal's pages: answers one <see cref="JoinMembershipAnswer"/> and one membership, or throws, and counts the calls.</summary>
internal sealed class FakeMembershipClient : IMembershipClient
{
    public JoinMembershipAnswer Answer { get; set; } = JoinMembershipAnswer.Joined;

    public MyMembershipResponse? MyMembership { get; set; }

    public ClientResult<MyMembershipResponse> PaymentAnswer { get; set; } = ClientResult.Problem<MyMembershipResponse>(HttpStatusCode.NotFound, string.Empty);

    public int PayCalls { get; private set; }

    public Exception? Failure { get; set; }

    public Exception? PaymentFailure { get; set; }

    public ClientResult<MyMembershipResponse> PauseAnswer { get; set; } = ClientResult.Problem<MyMembershipResponse>(HttpStatusCode.NotFound, string.Empty);

    public PauseRequest? PauseRequest { get; private set; }

    public ClientResult<MyMembershipResponse> EndPauseAnswer { get; set; } = ClientResult.Problem<MyMembershipResponse>(HttpStatusCode.NotFound, string.Empty);

    public int EndPauseCalls { get; private set; }

    public ClientResult<DateOnly> CancellationAnswer { get; set; } = ClientResult.Problem<DateOnly>(HttpStatusCode.NotFound, string.Empty);

    public Exception? CancellationFailure { get; set; }

    public int CancelCalls { get; private set; }

    public ClientResult<MyMembershipResponse> WithdrawCancellationAnswer { get; set; } = ClientResult.Problem<MyMembershipResponse>(HttpStatusCode.NotFound, string.Empty);

    public Exception? WithdrawCancellationFailure { get; set; }

    public int WithdrawCancellationCalls { get; private set; }

    public int Calls { get; private set; }

    /// <summary>What the first fee costs today (#1294); null is Membership not answering.</summary>
    public FirstFeeResponse? FirstFee { get; set; }

    public Task<FirstFeeResponse?> GetFirstFeeAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult(FirstFee);
    }

    /// <summary>The member id of each account that has joined; any other account answers null, as Membership's 404.</summary>
    public Dictionary<Guid, Guid> MemberIds { get; } = [];

    public Task<Guid?> GetMemberIdAsync(Guid accountId, CancellationToken cancellationToken)
    {
        return Task.FromResult(MemberIds.TryGetValue(accountId, out Guid memberId) ? memberId : (Guid?)null);
    }

    public string? AccessToken { get; private set; }

    public string? Name { get; private set; }

    /// <summary>The name of each member who gave one (#1024).</summary>
    public Dictionary<Guid, string> Names { get; } = [];

    /// <summary>When set, looking names up fails with it.</summary>
    public Exception? NamesFailure { get; set; }

    public Task<IReadOnlyDictionary<Guid, string>> GetNamesAsync(IReadOnlyCollection<Guid> memberIds, CancellationToken cancellationToken)
    {
        if (NamesFailure is not null)
        {
            return Task.FromException<IReadOnlyDictionary<Guid, string>>(NamesFailure);
        }

        return Task.FromResult<IReadOnlyDictionary<Guid, string>>(Names);
    }

    public int DeclinedJoins { get; private set; }

    public Task<JoinMembershipAnswer> JoinWithDeclinedChargeAsync(string? accessToken, string? name, CancellationToken cancellationToken)
    {
        DeclinedJoins++;
        return JoinAsync(accessToken, name, cancellationToken);
    }

    public Task<JoinMembershipAnswer> JoinAsync(string? accessToken, string? name, CancellationToken cancellationToken)
    {
        Calls++;
        AccessToken = accessToken;
        Name = name;
        if (Failure is not null)
        {
            return Task.FromException<JoinMembershipAnswer>(Failure);
        }

        return Task.FromResult(Answer);
    }

    public Task<MyMembershipResponse?> GetMyMembershipAsync(CancellationToken cancellationToken)
    {
        Calls++;
        if (Failure is not null)
        {
            return Task.FromException<MyMembershipResponse?>(Failure);
        }

        return Task.FromResult(MyMembership);
    }

    public Task<ClientResult<MyMembershipResponse>> PayAsync(CancellationToken cancellationToken)
    {
        PayCalls++;
        if (PaymentFailure is not null)
        {
            return Task.FromException<ClientResult<MyMembershipResponse>>(PaymentFailure);
        }

        return Task.FromResult(PaymentAnswer);
    }

    public Task<ClientResult<MyMembershipResponse>> PauseAsync(PauseRequest request, CancellationToken cancellationToken)
    {
        PauseRequest = request;
        return Task.FromResult(PauseAnswer);
    }

    public Task<ClientResult<MyMembershipResponse>> EndPauseAsync(CancellationToken cancellationToken)
    {
        EndPauseCalls++;
        return Task.FromResult(EndPauseAnswer);
    }

    public Task<ClientResult<DateOnly>> CancelAsync(CancellationToken cancellationToken)
    {
        CancelCalls++;
        if (CancellationFailure is not null)
        {
            return Task.FromException<ClientResult<DateOnly>>(CancellationFailure);
        }

        return Task.FromResult(CancellationAnswer);
    }

    public Task<ClientResult<MyMembershipResponse>> WithdrawCancellationAsync(CancellationToken cancellationToken)
    {
        WithdrawCancellationCalls++;
        if (WithdrawCancellationFailure is not null)
        {
            return Task.FromException<ClientResult<MyMembershipResponse>>(WithdrawCancellationFailure);
        }

        return Task.FromResult(WithdrawCancellationAnswer);
    }
}
