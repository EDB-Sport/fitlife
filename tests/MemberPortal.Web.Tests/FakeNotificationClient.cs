using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Notification;

namespace MemberPortal.Web.Tests;

/// <summary>Notification in front of the portal's pages: answers one list, or throws, and remembers the member id and the token.</summary>
internal sealed class FakeNotificationClient : INotificationClient
{
    public IReadOnlyList<NotificationResponse> Entries { get; set; } = [];

    public Exception? Failure { get; set; }

    public string? MemberId { get; private set; }

    public string? AccessToken { get; private set; }

    public int Calls { get; private set; }

    public int MineCalls { get; private set; }

    public Task<IReadOnlyList<NotificationResponse>> GetForMemberAsync(string memberId, string? accessToken, CancellationToken cancellationToken)
    {
        Calls++;
        MemberId = memberId;
        AccessToken = accessToken;
        if (Failure is not null)
        {
            return Task.FromException<IReadOnlyList<NotificationResponse>>(Failure);
        }

        return Task.FromResult(Entries);
    }

    public Task<IReadOnlyList<NotificationResponse>> GetMineAsync(CancellationToken cancellationToken)
    {
        MineCalls++;
        if (Failure is not null)
        {
            return Task.FromException<IReadOnlyList<NotificationResponse>>(Failure);
        }

        return Task.FromResult(Entries);
    }

    /// <summary>Gets each notification a Træner sent: the member, or null for all active members, and the text (#1118).</summary>
    public List<(Guid? MemberId, string Text)> Sent { get; } = [];

    /// <summary>Gets or sets what Notification answers a send.</summary>
    public ClientResult<int> SendAnswer { get; set; } = ClientResult.Ok(1);

    /// <inheritdoc />
    public Task<ClientResult<int>> SendFromTrainerAsync(Guid? memberId, string text, CancellationToken cancellationToken)
    {
        if (Failure is not null)
        {
            return Task.FromException<ClientResult<int>>(Failure);
        }

        Sent.Add((memberId, text));
        return Task.FromResult(SendAnswer);
    }
}
