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
}
