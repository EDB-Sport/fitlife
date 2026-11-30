using MemberPortal.Web.Clients.Notification;

namespace MemberPortal.Web.Tests;

/// <summary>Notification in front of the staff page: answers one list, or throws, and remembers the member id.</summary>
internal sealed class FakeNotificationClient : INotificationClient
{
    public IReadOnlyList<NotificationResponse> Entries { get; set; } = [];

    public Exception? Failure { get; set; }

    public string? MemberId { get; private set; }

    public int Calls { get; private set; }

    public Task<IReadOnlyList<NotificationResponse>> GetForMemberAsync(string memberId, CancellationToken cancellationToken)
    {
        Calls++;
        MemberId = memberId;
        if (Failure is not null)
        {
            return Task.FromException<IReadOnlyList<NotificationResponse>>(Failure);
        }

        return Task.FromResult(Entries);
    }
}
