using BookingService.Application;

namespace BookingService.Tests.Application;

/// <summary>
/// The cancelled memberships, with the rules of <see cref="ICancelledMembershipRepository"/>: a last training day before today
/// has ended, and a cancellation from before the member's last withdrawal is not kept (#1290). The MongoDB repository's own
/// tests check the same rules against the database.
/// </summary>
internal sealed class InMemoryCancelledMemberships : ICancelledMembershipRepository
{
    private readonly Dictionary<Guid, DateTimeOffset> _lastWithdrawnAt = [];

    public List<CancelledMembership> Stored { get; } = [];

    public Task SaveAsync(CancelledMembership cancelledMembership, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cancelledMembership);
        if (cancelledMembership.CancelledAt is { } cancelledAt)
        {
            bool takenBackSince = _lastWithdrawnAt.TryGetValue(cancelledMembership.MemberId, out DateTimeOffset withdrawnAt) && withdrawnAt >= cancelledAt;
            bool laterKept = Stored.Exists(stored => stored.MemberId == cancelledMembership.MemberId && stored.CancelledAt > cancelledAt);
            if (takenBackSince || laterKept)
            {
                return Task.CompletedTask;
            }
        }

        Stored.RemoveAll(stored => stored.MemberId == cancelledMembership.MemberId);
        Stored.Add(cancelledMembership);
        return Task.CompletedTask;
    }

    public Task WithdrawAsync(Guid memberId, DateTimeOffset withdrawnAt, CancellationToken cancellationToken)
    {
        if (!_lastWithdrawnAt.TryGetValue(memberId, out DateTimeOffset last) || withdrawnAt > last)
        {
            _lastWithdrawnAt[memberId] = withdrawnAt;
        }

        Stored.RemoveAll(stored => stored.MemberId == memberId && (stored.CancelledAt is null || stored.CancelledAt <= withdrawnAt));
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<CancelledMembership>> ListEndedAsync(DateOnly today, CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<CancelledMembership>>([.. Stored.Where(stored => stored.LastTrainingDay < today)]);
    }

    public Task RemoveAsync(Guid memberId, CancellationToken cancellationToken)
    {
        Stored.RemoveAll(stored => stored.MemberId == memberId);
        return Task.CompletedTask;
    }
}
