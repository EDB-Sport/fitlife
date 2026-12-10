using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Training;

namespace MemberPortal.Web.Tests;

/// <summary>Answers the Træner's calendar and the PT-forløb as set, or fails, and remembers what the page asked it to add, remove and start.</summary>
internal sealed class FakeTrainingClient : ITrainingClient
{
    public IReadOnlyList<AvailableTimeResponse> Answer { get; set; } = [];

    public Exception? Failure { get; set; }

    public Exception? PostFailure { get; set; }

    public ClientResult<int?> AddAnswer { get; set; } = ClientResult.Ok<int?>(null);

    public ClientResult<int?> RemoveAnswer { get; set; } = ClientResult.Ok<int?>(null);

    public List<AddAvailableTimeRequest> Added { get; } = [];

    public List<Guid> Removed { get; } = [];

    /// <summary>The trainer's PT-forløb (#1331).</summary>
    public IReadOnlyList<TrainingProgramResponse> Programs { get; set; } = [];

    /// <summary>The member's own PT-forløb (#1331).</summary>
    public IReadOnlyList<TrainingProgramResponse> MyPrograms { get; set; } = [];

    /// <summary>The file <see cref="GetMyTrainingDataExportAsync"/> answers with (#1114).</summary>
    public byte[] Export { get; set; } = [];

    public ClientResult<int?> StartAnswer { get; set; } = ClientResult.Ok<int?>(null);

    public ClientResult<int?> AddSessionAnswer { get; set; } = ClientResult.Ok<int?>(null);

    /// <summary>The members the page started a PT-forløb with.</summary>
    public List<Guid> Started { get; } = [];

    /// <summary>The træningspas the page added: the member's PT-forløb and the start.</summary>
    public List<(Guid MemberId, DateTimeOffset Start)> AddedSessions { get; } = [];

    /// <summary>The Samtykke the member has given (#1327).</summary>
    public IReadOnlyList<ConsentResponse> Consents { get; set; } = [];

    /// <summary>The member's log of helbredsdata reads (#1327).</summary>
    public IReadOnlyList<HealthDataReadResponse> Reads { get; set; } = [];

    public ClientResult<int?> GiveAnswer { get; set; } = ClientResult.Ok<int?>(null);

    public ClientResult<int?> WithdrawAnswer { get; set; } = ClientResult.Ok<int?>(null);

    /// <summary>The trainers the page gave a Samtykke to (#1327).</summary>
    public List<Guid> Given { get; } = [];

    /// <summary>The trainers the page withdrew the Samtykke from (#1327).</summary>
    public List<Guid> Withdrawn { get; } = [];

    public ClientResult<int?> TrainingDataAnswer { get; set; } = ClientResult.Ok<int?>(null);

    public ClientResult<int?> HealthDataAnswer { get; set; } = ClientResult.Ok<int?>(null);

    /// <summary>The træningsdata the page wrote (#1113): the member's PT-forløb, the træningspas and the data.</summary>
    public List<(Guid MemberId, Guid SessionId, TrainingData Data)> RecordedTrainingData { get; } = [];

    /// <summary>The helbredsdata the page wrote (#1113).</summary>
    public List<(Guid MemberId, Guid SessionId, HealthData Data)> RecordedHealthData { get; } = [];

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

    public Task<IReadOnlyList<TrainingProgramResponse>> GetTrainersTrainingProgramsAsync(CancellationToken cancellationToken)
    {
        if (Failure is not null)
        {
            return Task.FromException<IReadOnlyList<TrainingProgramResponse>>(Failure);
        }

        return Task.FromResult(Programs);
    }

    public Task<IReadOnlyList<TrainingProgramResponse>> GetMyTrainingProgramsAsync(CancellationToken cancellationToken)
    {
        if (Failure is not null)
        {
            return Task.FromException<IReadOnlyList<TrainingProgramResponse>>(Failure);
        }

        return Task.FromResult(MyPrograms);
    }

    public Task<ClientResult<int?>> StartTrainingProgramAsync(Guid memberId, CancellationToken cancellationToken)
    {
        if (PostFailure is not null)
        {
            return Task.FromException<ClientResult<int?>>(PostFailure);
        }

        Started.Add(memberId);
        return Task.FromResult(StartAnswer);
    }

    public Task<ClientResult<int?>> AddTrainingSessionAsync(Guid memberId, DateTimeOffset start, CancellationToken cancellationToken)
    {
        if (PostFailure is not null)
        {
            return Task.FromException<ClientResult<int?>>(PostFailure);
        }

        AddedSessions.Add((memberId, start));
        return Task.FromResult(AddSessionAnswer);
    }

    public Task<IReadOnlyList<ConsentResponse>> GetMyConsentsAsync(CancellationToken cancellationToken)
    {
        if (Failure is not null)
        {
            return Task.FromException<IReadOnlyList<ConsentResponse>>(Failure);
        }

        return Task.FromResult(Consents);
    }

    public Task<IReadOnlyList<HealthDataReadResponse>> GetMyHealthDataReadsAsync(CancellationToken cancellationToken)
    {
        if (Failure is not null)
        {
            return Task.FromException<IReadOnlyList<HealthDataReadResponse>>(Failure);
        }

        return Task.FromResult(Reads);
    }

    public Task<ClientResult<int?>> GiveConsentAsync(Guid trainerId, CancellationToken cancellationToken)
    {
        if (PostFailure is not null)
        {
            return Task.FromException<ClientResult<int?>>(PostFailure);
        }

        Given.Add(trainerId);
        return Task.FromResult(GiveAnswer);
    }

    public Task<ClientResult<int?>> WithdrawConsentAsync(Guid trainerId, CancellationToken cancellationToken)
    {
        if (PostFailure is not null)
        {
            return Task.FromException<ClientResult<int?>>(PostFailure);
        }

        Withdrawn.Add(trainerId);
        return Task.FromResult(WithdrawAnswer);
    }

    public Task<ClientResult<int?>> RecordTrainingDataAsync(Guid memberId, Guid sessionId, TrainingData data, CancellationToken cancellationToken)
    {
        if (PostFailure is not null)
        {
            return Task.FromException<ClientResult<int?>>(PostFailure);
        }

        RecordedTrainingData.Add((memberId, sessionId, data));
        return Task.FromResult(TrainingDataAnswer);
    }

    public Task<ClientResult<int?>> RecordHealthDataAsync(Guid memberId, Guid sessionId, HealthData data, CancellationToken cancellationToken)
    {
        if (PostFailure is not null)
        {
            return Task.FromException<ClientResult<int?>>(PostFailure);
        }

        RecordedHealthData.Add((memberId, sessionId, data));
        return Task.FromResult(HealthDataAnswer);
    }

    public Task<byte[]> GetMyTrainingDataExportAsync(CancellationToken cancellationToken)
    {
        if (Failure is not null)
        {
            return Task.FromException<byte[]>(Failure);
        }

        return Task.FromResult(Export);
    }
}
