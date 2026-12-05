using MembershipService.Application;
using MembershipService.Domain;

namespace MembershipService.Tests;

/// <summary>
/// Joining again after Afsluttet (#1041): a new membership for the same member; before that, still already a member. While the
/// ended membership owes a fee, the rejoin is refused (#1309).
/// </summary>
public sealed partial class JoinMembershipHandlerTests
{
    [Test]
    public async Task Join_AfterTheMembershipEnded_StartsANewMembershipForTheSameMember()
    {
        // Arrange (#1041): cancelled on 24 November, last training day 31 December, Afsluttet from 1 January
        JoinMembershipHandler handler = Handler();
        JoinResult first = await handler.HandleAsync(new JoinMembershipCommand("account-1"), CancellationToken.None);
        await CancelAsync(first);
        _clock.SetUtcNow(new DateTimeOffset(2027, 1, 1, 9, 0, 0, TimeSpan.Zero));

        // Act
        JoinResult again = await handler.HandleAsync(new JoinMembershipCommand("account-1"), CancellationToken.None);

        // Assert: a new membership for the same member, and it is the one found for the member
        Guid? memberId = first.Member?.Id;
        Membership? current = await _memberships.FindByMemberIdAsync(memberId ?? Guid.Empty, CancellationToken.None);
        Assert.Multiple(() =>
        {
            Assert.That((again.Joined, again.Member?.Id, again.Membership?.IsActive), Is.EqualTo((true, memberId, (bool?)true)));
            Assert.That((_members.Stored.Count, _memberships.Stored.Count), Is.EqualTo((1, 2)));
            Assert.That((current?.Id, current?.StartDate), Is.EqualTo((again.Membership?.Id, (DateOnly?)new DateOnly(2027, 1, 1))));
        });
    }

    [Test]
    public async Task Join_WhileCancelledUpToTheLastTrainingDay_IsRejected()
    {
        // Arrange (#1041): Opsagt, not yet Afsluttet, on the last training day
        JoinMembershipHandler handler = Handler();
        JoinResult first = await handler.HandleAsync(new JoinMembershipCommand("account-1"), CancellationToken.None);
        await CancelAsync(first);
        _clock.SetUtcNow(new DateTimeOffset(2026, 12, 31, 9, 0, 0, TimeSpan.Zero));

        // Act
        JoinResult again = await handler.HandleAsync(new JoinMembershipCommand("account-1"), CancellationToken.None);

        // Assert
        Assert.That((again.Joined, _memberships.Stored.Count, _payments.Charges.Count), Is.EqualTo((false, 1, 1)));
    }

    [Test]
    public async Task Join_AgainTwiceAtOnce_StartsOneMembershipAndChargesOnce()
    {
        // Arrange (review on #1239): Afsluttet, and a second rejoin of the same account (a double submit) runs to the end
        // while the first is between its read and its save
        JoinMembershipHandler handler = Handler();
        JoinResult first = await handler.HandleAsync(new JoinMembershipCommand("account-1"), CancellationToken.None);
        await CancelAsync(first);
        _clock.SetUtcNow(new DateTimeOffset(2027, 1, 1, 9, 0, 0, TimeSpan.Zero));
        JoinResult? other = null;
        _memberships.AfterNextFind = async () => other = await handler.HandleAsync(new JoinMembershipCommand("account-1"), CancellationToken.None).ConfigureAwait(false);

        // Act
        JoinResult again = await handler.HandleAsync(new JoinMembershipCommand("account-1"), CancellationToken.None);

        // Assert: one of them joins, the other is already a member; the ended and one new membership, two charges in all
        Assert.Multiple(() =>
        {
            Assert.That((again.Joined, other?.Joined), Is.EqualTo((false, (bool?)true)));
            Assert.That((_memberships.Stored.Count, _payments.Charges.Count), Is.EqualTo((2, 2)));
        });
    }

    [Test]
    public async Task Join_AfterTheMembershipEndedOwingAFee_IsRefusedWithoutAChargeOrANewMembership()
    {
        // Arrange (#1309, Lucas's decision: option 1): cancelled on 24 November, December's charge declined while Opsagt
        // (#920), Afsluttet from 1 January with that fee still owed
        JoinMembershipHandler handler = Handler();
        JoinResult first = await handler.HandleAsync(new JoinMembershipCommand("account-1"), CancellationToken.None);
        await CancelAsync(first);
        await DeclineChargeAsync(first, new DateOnly(2026, 12, 1));
        _clock.SetUtcNow(new DateTimeOffset(2027, 1, 1, 9, 0, 0, TimeSpan.Zero));

        // Act
        JoinResult again = await handler.HandleAsync(new JoinMembershipCommand("account-1"), CancellationToken.None);

        // Assert: refused for the owed fee, not as already a member; no new membership and no second charge
        Assert.Multiple(() =>
        {
            Assert.That((again.Joined, again.EndedMembershipOwesFee), Is.EqualTo((false, true)));
            Assert.That((_memberships.Stored.Count, _payments.Charges.Count), Is.EqualTo((1, 1)));
        });
    }

    [Test]
    public async Task Join_AfterTheOwedFeeOfTheEndedMembershipIsPaid_StartsANewMembership()
    {
        // Arrange (#1309): the Betal button on the ended membership pays the owed fee first
        JoinMembershipHandler handler = Handler();
        JoinResult first = await handler.HandleAsync(new JoinMembershipCommand("account-1"), CancellationToken.None);
        await CancelAsync(first);
        await DeclineChargeAsync(first, new DateOnly(2026, 12, 1));
        _clock.SetUtcNow(new DateTimeOffset(2027, 1, 1, 9, 0, 0, TimeSpan.Zero));
        Membership ended = await StoredAsync(first);
        ended.RegisterPayment();
        await _memberships.SaveAsync(ended, CancellationToken.None);

        // Act
        JoinResult again = await handler.HandleAsync(new JoinMembershipCommand("account-1"), CancellationToken.None);

        // Assert
        Assert.That((again.Joined, again.EndedMembershipOwesFee, _memberships.Stored.Count), Is.EqualTo((true, false, 2)));
    }

    [Test]
    public async Task Join_WhileActive_IsAlreadyAMemberAndOwesNoFee()
    {
        // Arrange
        JoinMembershipHandler handler = Handler();
        await handler.HandleAsync(new JoinMembershipCommand("account-1"), CancellationToken.None);

        // Act
        JoinResult again = await handler.HandleAsync(new JoinMembershipCommand("account-1"), CancellationToken.None);

        // Assert: the 409 stays AccountIsAlreadyAMember
        Assert.That((again.Joined, again.EndedMembershipOwesFee), Is.EqualTo((false, false)));
    }

    // A monthly charge declined on a day, as the charge job registers it
    private async Task DeclineChargeAsync(JoinResult joined, DateOnly day)
    {
        Membership stored = await StoredAsync(joined).ConfigureAwait(false);
        stored.RegisterDeclinedCharge(day);
        await _memberships.SaveAsync(stored, CancellationToken.None).ConfigureAwait(false);
    }

    private async Task<Membership> StoredAsync(JoinResult joined)
    {
        Guid memberId = joined.Member?.Id ?? throw new InvalidOperationException("Not joined");
        return await _memberships.FindByMemberIdAsync(memberId, CancellationToken.None).ConfigureAwait(false) ?? throw new InvalidOperationException("No membership");
    }

    // Cancels the stored membership on the clock's day, as CancelMembershipHandler does
    private async Task CancelAsync(JoinResult joined)
    {
        Guid memberId = joined.Member?.Id ?? throw new InvalidOperationException("Not joined");
        Membership stored = await _memberships.FindByMemberIdAsync(memberId, CancellationToken.None).ConfigureAwait(false) ?? throw new InvalidOperationException("No membership");
        stored.Cancel(DateOnly.FromDateTime(_clock.GetUtcNow().UtcDateTime));
        await _memberships.SaveAsync(stored, CancellationToken.None).ConfigureAwait(false);
    }
}
