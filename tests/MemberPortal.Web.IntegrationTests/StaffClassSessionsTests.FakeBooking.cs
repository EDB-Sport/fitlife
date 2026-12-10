using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Booking;

namespace MemberPortal.Web.IntegrationTests;

public partial class StaffClassSessionsTests
{
    /// <summary>Two class sessions; every staff change is accepted and remembered.</summary>
    private sealed class FakeBooking : IBookingClient
    {
        public int Calls { get; private set; }

        public List<(Guid ClassSessionId, DateTimeOffset StartsAt)> Moved { get; } = [];

        public List<Guid> Cancelled { get; } = [];

        public List<ScheduleClassSessionRequest> Scheduled { get; } = [];

        public Task<IReadOnlyList<ClassSessionResponse>> GetClassSessionsAsync(DateOnly? from, DateOnly? until, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult<IReadOnlyList<ClassSessionResponse>>([First, Second]);
        }

        public Task<ClientResult<int?>> ReserveAsync(Guid classSessionId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Staff reserve no seat here.");
        }

        public Task<ClientResult<int?>> JoinWaitlistAsync(Guid classSessionId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Staff join no waitlist here.");
        }

        public Task<ClientResult<int?>> ScheduleClassSessionAsync(ScheduleClassSessionRequest request, CancellationToken cancellationToken)
        {
            Scheduled.Add(request);
            return Task.FromResult(ClientResult.Ok<int?>(null));
        }

        public Task<ClientResult<int?>> ChangeStartAsync(Guid classSessionId, DateTimeOffset startsAt, CancellationToken cancellationToken)
        {
            Moved.Add((classSessionId, startsAt));
            return Task.FromResult(ClientResult.Ok<int?>(null));
        }

        public List<(Guid ClassSessionId, int Capacity)> CapacityChanges { get; } = [];

        public Task<ClientResult<int?>> ChangeCapacityAsync(Guid classSessionId, int capacity, CancellationToken cancellationToken)
        {
            CapacityChanges.Add((classSessionId, capacity));
            return Task.FromResult(ClientResult.Ok<int?>(null));
        }

        public Task<ClientResult<int?>> CancelClassSessionAsync(Guid classSessionId, CancellationToken cancellationToken)
        {
            Cancelled.Add(classSessionId);
            return Task.FromResult(ClientResult.Ok<int?>(null));
        }

        public Task<ParticipantsResponse> GetParticipantsAsync(Guid classSessionId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The list isn't opened here.");
        }

        public Task<MyReservationsResponse> GetMyReservationsAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Only /personale/hold is under test.");
        }

        public Task<ClientResult<int?>> CancelReservationAsync(Guid classSessionId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Only /personale/hold is under test.");
        }

        public Task<ClientResult<int?>> LeaveWaitlistAsync(Guid classSessionId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Only /personale/hold is under test.");
        }
    }
}
