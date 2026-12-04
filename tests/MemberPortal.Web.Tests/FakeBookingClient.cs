using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Booking;

namespace MemberPortal.Web.Tests;

/// <summary>
/// Booking in front of the portal's pages: answers a fixed class schedule or throws, counts the schedule calls, and
/// remembers which class sessions were reserved or waitlisted (#207), and what staff scheduled, moved or cancelled (#739).
/// </summary>
internal sealed class FakeBookingClient : IBookingClient
{
    public IReadOnlyList<ClassSessionResponse> ClassSessions { get; set; } = [];

    public Exception? Failure { get; set; }

    public int Calls { get; private set; }

    /// <summary>The window the page asked for, or null for Booking's own (#1205).</summary>
    public DateOnly? AskedFrom { get; private set; }

    /// <summary>The window's last day the page asked for, or null for Booking's own (#1205).</summary>
    public DateOnly? AskedTo { get; private set; }

    public ClientResult<int?> ReserveAnswer { get; set; } = ClientResult.Ok<int?>(null);

    public ClientResult<int?> JoinAnswer { get; set; } = ClientResult.Ok<int?>(1);

    /// <summary>When set, reserving and joining the waitlist fail with it.</summary>
    public Exception? PostFailure { get; set; }

    public List<Guid> Reserved { get; } = [];

    public List<Guid> Joined { get; } = [];

    /// <summary>The member's reservations and waitlist entries (#208).</summary>
    public MyReservationsResponse MyReservations { get; set; } = new([], []);

    /// <summary>When set, fetching the member's reservations fails with it (#208).</summary>
    public Exception? MyReservationsFailure { get; set; }

    public int MyReservationsCalls { get; private set; }

    public ClientResult<int?> CancelAnswer { get; set; } = ClientResult.Ok<int?>(null);

    public ClientResult<int?> LeaveAnswer { get; set; } = ClientResult.Ok<int?>(null);

    public List<Guid> Cancelled { get; } = [];

    public List<Guid> Left { get; } = [];

    public Task<IReadOnlyList<ClassSessionResponse>> GetClassSessionsAsync(DateOnly? from, DateOnly? until, CancellationToken cancellationToken)
    {
        Calls++;
        AskedFrom = from;
        AskedTo = until;
        if (Failure is not null)
        {
            return Task.FromException<IReadOnlyList<ClassSessionResponse>>(Failure);
        }

        return Task.FromResult(ClassSessions);
    }

    public Task<ClientResult<int?>> ReserveAsync(Guid classSessionId, CancellationToken cancellationToken)
    {
        Reserved.Add(classSessionId);
        return Answer(ReserveAnswer);
    }

    public Task<ClientResult<int?>> JoinWaitlistAsync(Guid classSessionId, CancellationToken cancellationToken)
    {
        Joined.Add(classSessionId);
        return Answer(JoinAnswer);
    }

    /// <summary>Who is on every class session (#1024).</summary>
    public ParticipantsResponse Participants { get; set; } = new([], []);

    /// <summary>When set, reading who is on a class session fails with it.</summary>
    public Exception? ParticipantsFailure { get; set; }

    public List<Guid> ParticipantsAskedFor { get; } = [];

    public Task<ParticipantsResponse> GetParticipantsAsync(Guid classSessionId, CancellationToken cancellationToken)
    {
        ParticipantsAskedFor.Add(classSessionId);
        if (ParticipantsFailure is not null)
        {
            return Task.FromException<ParticipantsResponse>(ParticipantsFailure);
        }

        return Task.FromResult(Participants);
    }

    public ClientResult<int?> StaffAnswer { get; set; } = ClientResult.Ok<int?>(null);

    public List<ScheduleClassSessionRequest> Scheduled { get; } = [];

    /// <summary>The answers to the next class sessions staff schedule, first to first; <see cref="StaffAnswer"/> when there are no more (#1144).</summary>
    public Queue<ClientResult<int?>> ScheduleAnswers { get; } = new();

    // Booking answers a schedule request when this is done, so a test can let the answer come later, as over HTTP
    public Task ScheduleDelay { get; set; } = Task.CompletedTask;

    public List<(Guid ClassSessionId, DateTimeOffset StartsAt)> Moved { get; } = [];

    public List<Guid> CancelledClassSessions { get; } = [];

    public List<(Guid ClassSessionId, int Capacity)> CapacityChanges { get; } = [];

    public async Task<ClientResult<int?>> ScheduleClassSessionAsync(ScheduleClassSessionRequest request, CancellationToken cancellationToken)
    {
        await ScheduleDelay.ConfigureAwait(false);
        Scheduled.Add(request);
        if (ScheduleAnswers.TryDequeue(out ClientResult<int?>? next))
        {
            return await Answer(next).ConfigureAwait(false);
        }

        return await Answer(StaffAnswer).ConfigureAwait(false);
    }

    public Task<ClientResult<int?>> ChangeStartAsync(Guid classSessionId, DateTimeOffset startsAt, CancellationToken cancellationToken)
    {
        Moved.Add((classSessionId, startsAt));
        return Answer(StaffAnswer);
    }

    public Task<ClientResult<int?>> ChangeCapacityAsync(Guid classSessionId, int capacity, CancellationToken cancellationToken)
    {
        CapacityChanges.Add((classSessionId, capacity));
        return Answer(StaffAnswer);
    }

    public Task<ClientResult<int?>> CancelClassSessionAsync(Guid classSessionId, CancellationToken cancellationToken)
    {
        CancelledClassSessions.Add(classSessionId);
        return Answer(StaffAnswer);
    }

    public Task<MyReservationsResponse> GetMyReservationsAsync(CancellationToken cancellationToken)
    {
        MyReservationsCalls++;
        if (MyReservationsFailure is not null)
        {
            return Task.FromException<MyReservationsResponse>(MyReservationsFailure);
        }

        return Task.FromResult(MyReservations);
    }

    public Task<ClientResult<int?>> CancelReservationAsync(Guid classSessionId, CancellationToken cancellationToken)
    {
        Cancelled.Add(classSessionId);
        return Answer(CancelAnswer);
    }

    public Task<ClientResult<int?>> LeaveWaitlistAsync(Guid classSessionId, CancellationToken cancellationToken)
    {
        Left.Add(classSessionId);
        return Answer(LeaveAnswer);
    }

    private Task<ClientResult<int?>> Answer(ClientResult<int?> answer)
    {
        if (PostFailure is not null)
        {
            return Task.FromException<ClientResult<int?>>(PostFailure);
        }

        return Task.FromResult(answer);
    }
}
