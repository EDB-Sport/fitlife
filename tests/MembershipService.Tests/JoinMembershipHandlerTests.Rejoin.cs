using MembershipService.Application;
using MembershipService.Domain;

namespace MembershipService.Tests;

/// <summary>Joining again after Afsluttet (#1041): a new membership for the same member; before that, still already a member.</summary>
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

    // Cancels the stored membership on the clock's day, as CancelMembershipHandler does
    private async Task CancelAsync(JoinResult joined)
    {
        Guid memberId = joined.Member?.Id ?? throw new InvalidOperationException("Not joined");
        Membership stored = await _memberships.FindByMemberIdAsync(memberId, CancellationToken.None).ConfigureAwait(false) ?? throw new InvalidOperationException("No membership");
        stored.Cancel(DateOnly.FromDateTime(_clock.GetUtcNow().UtcDateTime));
        await _memberships.SaveAsync(stored, CancellationToken.None).ConfigureAwait(false);
    }
}
