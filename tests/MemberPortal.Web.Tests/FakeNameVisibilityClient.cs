using System.Net;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Membership;

namespace MemberPortal.Web.Tests;

/// <summary>Answers the first names and the choice as set, or fails, and remembers what was asked.</summary>
internal sealed class FakeNameVisibilityClient : INameVisibilityClient
{
    public IReadOnlyList<string> FirstNames { get; set; } = [];

    public Exception? Failure { get; set; }

    public List<Guid> AskedFor { get; } = [];

    public ClientResult<int?> ChoiceAnswer { get; set; } = ClientResult.Ok<int?>(null);

    public List<bool> Choices { get; } = [];

    public Task<IReadOnlyList<string>> GetFirstNamesAsync(IReadOnlyCollection<Guid> memberIds, CancellationToken cancellationToken)
    {
        AskedFor.AddRange(memberIds);
        if (Failure is not null)
        {
            return Task.FromException<IReadOnlyList<string>>(Failure);
        }

        return Task.FromResult(FirstNames);
    }

    public Task<ClientResult<int?>> ChooseAsync(bool visible, CancellationToken cancellationToken)
    {
        Choices.Add(visible);
        if (Failure is not null)
        {
            return Task.FromException<ClientResult<int?>>(Failure);
        }

        return Task.FromResult(ChoiceAnswer);
    }

    /// <summary>Membership has no member for the account.</summary>
    public static ClientResult<int?> NotAMember()
    {
        return ClientResult.Problem<int?>(HttpStatusCode.NotFound, string.Empty);
    }
}
