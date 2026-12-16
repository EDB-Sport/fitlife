using MemberPortal.Web.Clients.Identity;

namespace MemberPortal.Web.Tests;

/// <summary>Identity's Glemt adgangskode in front of <c>/glemt-adgangskode</c> and <c>/nulstil-adgangskode</c> (#1098): answers, or throws, and remembers the requests.</summary>
internal sealed class FakePasswordResetClient : IPasswordResetClient
{
    public ResetPasswordAnswer Answer { get; set; } = ResetPasswordAnswer.PasswordReset;

    public Exception? Failure { get; set; }

    public List<PasswordResetLinkRequest> LinkRequests { get; } = [];

    public List<ResetPasswordRequest> ResetRequests { get; } = [];

    public Task RequestLinkAsync(PasswordResetLinkRequest request, CancellationToken cancellationToken)
    {
        LinkRequests.Add(request);
        if (Failure is not null)
        {
            return Task.FromException(Failure);
        }

        return Task.CompletedTask;
    }

    public Task<ResetPasswordAnswer> ResetAsync(ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        ResetRequests.Add(request);
        if (Failure is not null)
        {
            return Task.FromException<ResetPasswordAnswer>(Failure);
        }

        return Task.FromResult(Answer);
    }
}
