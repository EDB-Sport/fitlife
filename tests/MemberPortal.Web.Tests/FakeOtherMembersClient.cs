using MemberPortal.Web.Clients.Booking;

namespace MemberPortal.Web.Tests;

/// <summary>Answers the other members on a class session as set, or fails, and remembers the class sessions asked for.</summary>
internal sealed class FakeOtherMembersClient : IOtherMembersClient
{
    public IReadOnlyList<Guid> Answer { get; set; } = [];

    public Exception? Failure { get; set; }

    public List<Guid> AskedFor { get; } = [];

    public Task<IReadOnlyList<Guid>> GetOtherMembersAsync(Guid classSessionId, CancellationToken cancellationToken)
    {
        AskedFor.Add(classSessionId);
        if (Failure is not null)
        {
            return Task.FromException<IReadOnlyList<Guid>>(Failure);
        }

        return Task.FromResult(Answer);
    }
}
