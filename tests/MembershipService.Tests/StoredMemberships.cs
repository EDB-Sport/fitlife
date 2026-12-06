using MembershipService.Application;
using MembershipService.Domain;

namespace MembershipService.Tests;

/// <summary>
/// Memberships kept as copies, as a database keeps them: a change is stored only when it is saved (#753).
/// </summary>
internal sealed class StoredMemberships : IMembershipRepository
{
    private readonly Dictionary<Guid, Membership> _byMemberId = [];
    private readonly Dictionary<Guid, int> _refusedSaves = [];

    /// <summary>Thrown once, by the first list.</summary>
    public Exception? FirstListFailure { get; set; }

    /// <summary>Completes when the memberships have been listed once, also when that list fails.</summary>
    public Task FirstList => _firstList.Task;

    private readonly TaskCompletionSource _firstList = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// The member's next <paramref name="count"/> saves are refused, as when another request or job saved the membership since
    /// it was read (#945): they throw <see cref="ConcurrencyConflictException"/> and store nothing.
    /// </summary>
    /// <param name="memberId">The member id.</param>
    /// <param name="count">How many saves are refused.</param>
    public void RefuseSaves(Guid memberId, int count)
    {
        _refusedSaves[memberId] = count;
    }

    /// <summary>Stores a copy, without counting it as a save of the code under test.</summary>
    /// <param name="membership">The membership.</param>
    public void Put(Membership membership)
    {
        _byMemberId[membership.MemberId] = Copy(membership);
    }

    /// <summary>The membership as stored now.</summary>
    /// <param name="memberId">The member id.</param>
    /// <returns>A copy.</returns>
    public Membership Get(Guid memberId)
    {
        return Copy(_byMemberId[memberId]);
    }

    public Task<IReadOnlyList<Guid>> ListMemberIdsAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _firstList.TrySetResult();
        if (FirstListFailure is { } failure)
        {
            FirstListFailure = null;
            return Task.FromException<IReadOnlyList<Guid>>(failure);
        }

        return Task.FromResult<IReadOnlyList<Guid>>([.. _byMemberId.Keys]);
    }

    public Task<Membership?> FindByMemberIdAsync(Guid memberId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!_byMemberId.TryGetValue(memberId, out Membership? stored))
        {
            return Task.FromResult<Membership?>(null);
        }

        return Task.FromResult<Membership?>(Copy(stored));
    }

    /// <summary>The events saved with the memberships (#1032), only those of a save that was stored.</summary>
    public SavedEvents Saved { get; } = new();

    public Task SaveAsync(Membership membership, CancellationToken cancellationToken)
    {
        return SaveAsync(membership, [], cancellationToken);
    }

    public Task SaveAsync(Membership membership, IReadOnlyList<PendingEvent> pendingEvents, CancellationToken cancellationToken)
    {
        // As the MongoDB driver: a cancelled token stops the save
        cancellationToken.ThrowIfCancellationRequested();
        if (_refusedSaves.TryGetValue(membership.MemberId, out int refused) && refused > 0)
        {
            _refusedSaves[membership.MemberId] = refused - 1;
            return Task.FromException(new ConcurrencyConflictException("Saved by another request since it was read."));
        }

        Put(membership);
        Saved.Add(pendingEvents);
        return Task.CompletedTask;
    }

    public Task AddAsync(Membership membership, CancellationToken cancellationToken)
    {
        throw new NotSupportedException("The monthly charge never adds a membership.");
    }

    public Task RemoveAsync(Guid membershipId, CancellationToken cancellationToken)
    {
        throw new NotSupportedException("The monthly charge never removes a membership.");
    }

    private static Membership Copy(Membership membership)
    {
        var copy = Membership.Restore(membership.Id, membership.MemberId, membership.Type, membership.Status, membership.StartDate);
        copy.RestorePausePeriod(membership.PausedFrom, membership.PausedTo);
        copy.RestoreLastCharge(membership.LastCharge);
        copy.RestoreOwedFees(membership.OwedFees);
        copy.RestorePaymentDeadline(membership.PaymentMissingSince, membership.PaymentDeadlineAnnounced);
        copy.RestoreLastTrainingDay(membership.LastTrainingDay);
        copy.RestoreStaffSince(membership.StaffSince);
        return copy;
    }
}
