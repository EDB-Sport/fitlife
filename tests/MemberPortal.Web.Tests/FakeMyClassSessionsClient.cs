using MemberPortal.Web.Clients.Booking;

namespace MemberPortal.Web.Tests;

/// <summary>Answers the Træner's own class sessions as set, or fails.</summary>
internal sealed class FakeMyClassSessionsClient : IMyClassSessionsClient
{
    public IReadOnlyList<MyClassSessionResponse> Answer { get; set; } = [];

    public Exception? Failure { get; set; }

    public Task<IReadOnlyList<MyClassSessionResponse>> GetMyClassSessionsAsync(CancellationToken cancellationToken)
    {
        if (Failure is not null)
        {
            return Task.FromException<IReadOnlyList<MyClassSessionResponse>>(Failure);
        }

        return Task.FromResult(Answer);
    }
}
