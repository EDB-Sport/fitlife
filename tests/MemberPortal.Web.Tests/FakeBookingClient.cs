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

    public BookingAnswer ReserveAnswer { get; set; } = BookingAnswer.Accepted();

    public BookingAnswer JoinAnswer { get; set; } = BookingAnswer.Accepted(position: 1);

    /// <summary>When set, reserving and joining the waitlist fail with it.</summary>
    public Exception? PostFailure { get; set; }

    public List<Guid> Reserved { get; } = [];

    public List<Guid> Joined { get; } = [];

    public Task<IReadOnlyList<ClassSessionResponse>> GetClassSessionsAsync(CancellationToken cancellationToken)
    {
        Calls++;
        if (Failure is not null)
        {
            return Task.FromException<IReadOnlyList<ClassSessionResponse>>(Failure);
        }

        return Task.FromResult(ClassSessions);
    }

    public Task<BookingAnswer> ReserveAsync(Guid classSessionId, CancellationToken cancellationToken)
    {
        Reserved.Add(classSessionId);
        return Answer(ReserveAnswer);
    }

    public Task<BookingAnswer> JoinWaitlistAsync(Guid classSessionId, CancellationToken cancellationToken)
    {
        Joined.Add(classSessionId);
        return Answer(JoinAnswer);
    }

    public BookingAnswer StaffAnswer { get; set; } = BookingAnswer.Accepted();

    public List<ScheduleClassSessionRequest> Scheduled { get; } = [];

    public List<(Guid ClassSessionId, DateTimeOffset StartsAt)> Moved { get; } = [];

    public List<Guid> Cancelled { get; } = [];

    public Task<BookingAnswer> ScheduleClassSessionAsync(ScheduleClassSessionRequest request, CancellationToken cancellationToken)
    {
        Scheduled.Add(request);
        return Answer(StaffAnswer);
    }

    public Task<BookingAnswer> ChangeStartAsync(Guid classSessionId, DateTimeOffset startsAt, CancellationToken cancellationToken)
    {
        Moved.Add((classSessionId, startsAt));
        return Answer(StaffAnswer);
    }

    public Task<BookingAnswer> CancelClassSessionAsync(Guid classSessionId, CancellationToken cancellationToken)
    {
        Cancelled.Add(classSessionId);
        return Answer(StaffAnswer);
    }

    private Task<BookingAnswer> Answer(BookingAnswer answer)
    {
        if (PostFailure is not null)
        {
            return Task.FromException<BookingAnswer>(PostFailure);
        }

        return Task.FromResult(answer);
    }
}
