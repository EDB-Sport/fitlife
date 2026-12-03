using MemberPortal.Web.Clients.Identity;

namespace MemberPortal.Web.Tests;

/// <summary>Identity's password change in front of <c>/skift-adgangskode</c>: answers one <see cref="ChangePasswordAnswer"/>, or throws, and remembers the requests.</summary>
internal sealed class FakeAccountPasswordClient : IAccountPasswordClient
{
    public ChangePasswordAnswer Answer { get; set; } = ChangePasswordAnswer.Changed;

    public Exception? Failure { get; set; }

    public List<ChangePasswordRequest> Requests { get; } = [];

    public Task<ChangePasswordAnswer> ChangeAsync(ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        if (Failure is not null)
        {
            return Task.FromException<ChangePasswordAnswer>(Failure);
        }

        return Task.FromResult(Answer);
    }
}
