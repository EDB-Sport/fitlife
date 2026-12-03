using System.Collections.Concurrent;
using IdentityService.Application;

namespace IdentityService.IntegrationTests.Accounts;

/// <summary>The faked mail sender of the endpoint tests (#1097): keeps each mail's address and token instead of sending it.</summary>
internal sealed class RecordingPasswordResetMailSender : IPasswordResetMailSender
{
    private readonly ConcurrentQueue<(string Email, string Token)> _mails = new();

    /// <summary>Every mail "sent", in order.</summary>
    public IReadOnlyCollection<(string Email, string Token)> Mails => _mails;

    public Task SendAsync(string email, string token, CancellationToken cancellationToken)
    {
        _mails.Enqueue((email, token));
        return Task.CompletedTask;
    }
}
