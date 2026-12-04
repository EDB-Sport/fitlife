using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Training;

namespace MemberPortal.Web.Tests;

/// <summary>Answers the Træner's calendar as set, or fails, and remembers what the page asked it to add and remove.</summary>
internal sealed class FakeTrainingClient : ITrainingClient
{
    public IReadOnlyList<AvailableTimeResponse> Answer { get; set; } = [];

    public Exception? Failure { get; set; }

    public Exception? PostFailure { get; set; }

    public ClientResult<int?> AddAnswer { get; set; } = ClientResult.Ok<int?>(null);

    public ClientResult<int?> RemoveAnswer { get; set; } = ClientResult.Ok<int?>(null);

    public List<AddAvailableTimeRequest> Added { get; } = [];

    public List<Guid> Removed { get; } = [];

    public Task<IReadOnlyList<AvailableTimeResponse>> GetMyAvailableTimesAsync(CancellationToken cancellationToken)
    {
        if (Failure is not null)
        {
            return Task.FromException<IReadOnlyList<AvailableTimeResponse>>(Failure);
        }

        return Task.FromResult(Answer);
    }

    public Task<ClientResult<int?>> AddAvailableTimeAsync(AddAvailableTimeRequest request, CancellationToken cancellationToken)
    {
        if (PostFailure is not null)
        {
            return Task.FromException<ClientResult<int?>>(PostFailure);
        }

        Added.Add(request);
        return Task.FromResult(AddAnswer);
    }

    public Task<ClientResult<int?>> RemoveAvailableTimeAsync(Guid id, CancellationToken cancellationToken)
    {
        if (PostFailure is not null)
        {
            return Task.FromException<ClientResult<int?>>(PostFailure);
        }

        Removed.Add(id);
        return Task.FromResult(RemoveAnswer);
    }
}
