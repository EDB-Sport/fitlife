using FitLife.Contracts.Testing;
using FitLife.Messaging.Events;
using MembershipService.Application;
using MembershipService.Domain;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace MembershipService.Tests;

/// <summary>Joining FitLife: one member per account, with an active membership (#170).</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // fresh in-memory stores for every test
public sealed partial class JoinMembershipHandlerTests
{
    private readonly InMemoryMembers _members = new();
    private readonly SavedEvents _saved = new();
    private readonly InMemoryMemberships _memberships;
    private readonly StubPaymentProvider _payments = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 24, 9, 0, 0, TimeSpan.Zero));

    public JoinMembershipHandlerTests()
    {
        _memberships = new InMemoryMemberships(_saved);
    }

    private JoinMembershipHandler Handler()
    {
        return new JoinMembershipHandler(
            _members,
            _memberships,
            new MembershipFee(_payments, Options.Create(new MembershipFeeSettings { MonthlyFeeDkk = 350m })),
            _clock);
    }

    [Test]
    public async Task Join_NewAccount_CreatesAMemberWithAnActiveMembership()
    {
        // Arrange
        JoinMembershipHandler handler = Handler();

        // Act
        JoinResult result = await handler.HandleAsync(new JoinMembershipCommand("account-1"), CancellationToken.None);

        // Assert
        Assert.That(result.Joined, Is.True);
        Assert.That(_members.Stored.Single().AccountId, Is.EqualTo("account-1"));
        Assert.That(_memberships.Stored.Single().MemberId, Is.EqualTo(result.Member?.Id));
        Assert.That(result.Membership?.IsActive, Is.True);
    }

    // Staff are always members, free of charge (#1140): a Træner or Admin gets an active Personalemedlemskab with no fee
    [Test]
    public async Task Join_AsStaff_GetsAnActiveStaffMembershipWithoutACharge()
    {
        // Arrange
        _payments.Paid = false;
        JoinMembershipHandler handler = Handler();

        // Act
        JoinResult result = await handler.HandleAsync(new JoinMembershipCommand("staff-1", IsStaff: true), CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.Membership?.Type, Is.EqualTo(MembershipType.Staff));
            Assert.That(result.Membership?.IsActive, Is.True);
            Assert.That(result.Membership?.OwesFee, Is.False);
            Assert.That(_payments.Charges, Is.Empty);
            Assert.That(_saved.Events, Is.Empty);
        });
    }

    // A paying Medlem who is later given Træner or Admin stops paying (review on #1142): the staff join turns the
    // Standard membership into the Personalemedlemskab
    [Test]
    public async Task Join_AsStaffForAPayingMember_MakesTheirMembershipAFreeStaffMembership()
    {
        // Arrange
        JoinMembershipHandler handler = Handler();
        JoinResult joined = await handler.HandleAsync(new JoinMembershipCommand("medlem-1"), CancellationToken.None);
        _payments.Charges.Clear();

        // Act
        JoinResult result = await handler.HandleAsync(new JoinMembershipCommand("medlem-1", IsStaff: true), CancellationToken.None);

        // Assert
        Membership stored = _memberships.Stored.Single();
        Assert.Multiple(() =>
        {
            Assert.That(result.Joined, Is.False, "the account was a member already");
            Assert.That(_members.Stored, Has.Count.EqualTo(1));
            Assert.That(stored.Id, Is.EqualTo(joined.Membership?.Id));
            Assert.That(stored.Type, Is.EqualTo(MembershipType.Staff));
            Assert.That(stored.IsActive, Is.True);
            Assert.That(_payments.Charges, Is.Empty);
        });
    }

    [Test]
    public async Task Join_NewAccount_StartsTheMembershipToday()
    {
        // Arrange
        JoinMembershipHandler handler = Handler();

        // Act
        JoinResult result = await handler.HandleAsync(new JoinMembershipCommand("account-1"), CancellationToken.None);

        // Assert
        Assert.That(result.Membership?.StartDate, Is.EqualTo(new DateOnly(2026, 11, 24)));
    }

    [Test]
    public async Task Join_AfterDanishMidnight_StartsTheMembershipOnTheDanishDate()
    {
        // Arrange: 23:30 UTC on 30 Nov is 00:30 on 1 Dec in Denmark (#1295)
        _clock.SetUtcNow(new DateTimeOffset(2026, 11, 30, 23, 30, 0, TimeSpan.Zero));
        JoinMembershipHandler handler = Handler();

        // Act
        JoinResult result = await handler.HandleAsync(new JoinMembershipCommand("account-1"), CancellationToken.None);

        // Assert
        Assert.That(result.Membership?.StartDate, Is.EqualTo(new DateOnly(2026, 12, 1)));
    }

    [Test]
    public async Task Join_WhenAccountIsAlreadyAMember_IsRejected()
    {
        // Arrange
        JoinMembershipHandler handler = Handler();
        await handler.HandleAsync(new JoinMembershipCommand("account-1"), CancellationToken.None);

        // Act
        JoinResult result = await handler.HandleAsync(new JoinMembershipCommand("account-1"), CancellationToken.None);

        // Assert
        Assert.That(result.Joined, Is.False);
        Assert.That(_members.Stored, Has.Count.EqualTo(1));
        Assert.That(_memberships.Stored, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Join_WhenAnotherJoinForTheAccountWinsTheRace_IsRejectedAndLeavesNoMembership()
    {
        // Arrange: the lookup misses the other join, the store's unique account id catches it
        _members.RejectNextAdd = true;
        JoinMembershipHandler handler = Handler();

        // Act
        JoinResult result = await handler.HandleAsync(new JoinMembershipCommand("account-1"), CancellationToken.None);

        // Assert
        Assert.That(result.Joined, Is.False);
        Assert.That(_memberships.Stored, Is.Empty);
    }

    [Test]
    public async Task Join_WhenTheFirstFeeIsDeclined_TheMembershipHasPaymentMissing()
    {
        // Arrange
        _payments.Paid = false;
        JoinMembershipHandler handler = Handler();

        // Act
        JoinResult result = await handler.HandleAsync(new JoinMembershipCommand("account-1"), CancellationToken.None);

        // Assert
        Assert.That(result.Membership?.Status, Is.EqualTo(MembershipStatus.PaymentMissing));
        Assert.That(_memberships.Stored.Single().Status, Is.EqualTo(MembershipStatus.PaymentMissing));
    }

    [Test]
    public async Task Join_WhenTheFirstFeeIsPaid_StoresAnActiveMembership()
    {
        // Arrange
        JoinMembershipHandler handler = Handler();

        // Act
        await handler.HandleAsync(new JoinMembershipCommand("account-1"), CancellationToken.None);

        // Assert
        Assert.That(_memberships.Stored.Single().Status, Is.EqualTo(MembershipStatus.Active));
    }

    [Test]
    public async Task Join_WhenTheChargeIsInterrupted_LeavesNoActiveMembership()
    {
        // Arrange: the request is cancelled while the provider is charging, as when the client goes away
        _payments.Interrupt = true;
        JoinMembershipHandler handler = Handler();

        // Act
        Func<Task> act = () => handler.HandleAsync(new JoinMembershipCommand("account-1"), CancellationToken.None);

        // Assert
        await Assert.ThatAsync(act, Throws.InstanceOf<OperationCanceledException>()).ConfigureAwait(false);
        Assert.That(_memberships.Stored.Single().Status, Is.EqualTo(MembershipStatus.PaymentMissing));
    }

    [Test]
    public async Task Join_NewAccount_ChargesThePartOfTheMonthlyFeeForTheDaysLeftOfTheMonth()
    {
        // Arrange: 24 November, so 7 of November's 30 days are left, the joining day included (#1294)
        JoinMembershipHandler handler = Handler();

        // Act
        JoinResult result = await handler.HandleAsync(new JoinMembershipCommand("account-1"), CancellationToken.None);

        // Assert: 350 * 7 / 30 = 81.666..., rounded to whole øre
        Assert.That(_payments.Charges, Is.EqualTo(new[] { (result.Member?.Id ?? Guid.Empty, 81.67m) }));
    }

    [Test]
    public async Task Join_WhenAccountIsAlreadyAMember_ChargesNothing()
    {
        // Arrange
        JoinMembershipHandler handler = Handler();
        await handler.HandleAsync(new JoinMembershipCommand("account-1"), CancellationToken.None);

        // Act
        await handler.HandleAsync(new JoinMembershipCommand("account-1"), CancellationToken.None);

        // Assert
        Assert.That(_payments.Charges, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task HandleAsync_WhenTheRequestIsCancelledDuringTheCharge_StillSavesTheMembershipAsActive()
    {
        // Arrange: the caller goes away after the provider has taken the charge (#544)
        using var request = new CancellationTokenSource();
        _payments.DuringCharge = request.Cancel;
        JoinMembershipHandler handler = Handler();

        // Act
        JoinResult result = await handler.HandleAsync(new JoinMembershipCommand("account-1"), request.Token);

        // Assert
        Assert.That(result.Joined, Is.True);
        Assert.That(_memberships.Stored.Single().Status, Is.EqualTo(MembershipStatus.Active));
    }

    [Test]
    public async Task HandleAsync_WhenTheRequestIsCancelledBeforeTheCharge_ChargesNothing()
    {
        // Arrange
        using var request = new CancellationTokenSource();
        await request.CancelAsync().ConfigureAwait(false);
        JoinMembershipHandler handler = Handler();

        // Act
        Func<Task> act = () => handler.HandleAsync(new JoinMembershipCommand("account-1"), request.Token);

        // Assert
        await Assert.ThatAsync(act, Throws.InstanceOf<OperationCanceledException>()).ConfigureAwait(false);
        Assert.That(_payments.Charges, Is.Empty);
    }

    [Test]
    public async Task HandleAsync_WhenTheChargeFails_SavesPaymentFailedWithTheMembership()
    {
        // Arrange: #251, #1032: the membership is stored with Betaling mangler, and PaymentFailed is saved with it for the job
        _payments.Paid = false;
        JoinMembershipHandler handler = Handler();

        // Act
        JoinResult result = await handler.HandleAsync(new JoinMembershipCommand("account-1"), CancellationToken.None);

        // Assert
        Assert.That(_saved.Events, Is.EqualTo(new object[] { new PaymentFailed(result.Member?.Id.ToString() ?? "", _clock.GetUtcNow()) }));
    }

    [Test]
    public async Task HandleAsync_WhenTheChargeFails_SavesAnEventThatMatchesTheSchema()
    {
        // Arrange
        _payments.Paid = false;
        await Handler().HandleAsync(new JoinMembershipCommand("account-1"), CancellationToken.None);
        PendingEvent saved = _saved.Pending.Single();

        // Act
        IReadOnlyList<string> errors = EventSchemas.Validate(saved.RoutingKey, saved.Body);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(saved.RoutingKey, Is.EqualTo(PaymentFailed.RoutingKey));
            Assert.That(errors, Is.Empty);
        });
    }

    [Test]
    public async Task HandleAsync_WhenTheChargeIsAccepted_SavesNoEvent()
    {
        // Act
        await Handler().HandleAsync(new JoinMembershipCommand("account-1"), CancellationToken.None);

        // Assert
        Assert.That(_saved.Events, Is.Empty);
    }

    private sealed class StubPaymentProvider : IPaymentProvider
    {
        public bool Paid { get; set; } = true;

        /// <summary>Runs while the charge is being made, before the provider answers.</summary>
        public Action? DuringCharge { get; set; }

        public bool Interrupt { get; set; }

        public List<(Guid MemberId, decimal AmountDkk)> Charges { get; } = [];

        public Task<bool> ChargeMembershipFeeAsync(Guid memberId, decimal amountDkk, CancellationToken cancellationToken)
        {
            Charges.Add((memberId, amountDkk));
            if (Interrupt)
            {
                throw new OperationCanceledException("The request was cancelled while the fee was being charged.");
            }

            DuringCharge?.Invoke();
            return Task.FromResult(Paid);
        }
    }

    private sealed class InMemoryMembers : IMemberRepository
    {
        public List<Member> Stored { get; } = [];

        public bool RejectNextAdd { get; set; }

        public Task<Member?> FindByAccountIdAsync(string accountId, CancellationToken cancellationToken)
        {
            return Task.FromResult(Stored.Find(member => string.Equals(member.AccountId, accountId, StringComparison.Ordinal)));
        }

        public Task<IReadOnlyList<Member>> FindByIdsAsync(IReadOnlyCollection<Guid> memberIds, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Joining never looks members up by id.");
        }

        public Task SaveAsync(Member member, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Joining never changes a member.");
        }

        public Task<bool> TryAddAsync(Member member, CancellationToken cancellationToken)
        {
            if (RejectNextAdd || Stored.Exists(stored => string.Equals(stored.AccountId, member.AccountId, StringComparison.Ordinal)))
            {
                RejectNextAdd = false;
                return Task.FromResult(false);
            }

            Stored.Add(member);
            return Task.FromResult(true);
        }
    }

    private sealed class InMemoryMemberships(SavedEvents saved) : IMembershipRepository
    {
        public List<Membership> Stored { get; } = [];

        // Runs once, after the next find: another request that gets there between this one's read and its writes
        public Func<Task>? AfterNextFind { get; set; }

        // Copies, as a database does: a change to a membership is stored only when it is saved
        private static Membership Copy(Membership membership)
        {
            var copy = Membership.Restore(membership.Id, membership.MemberId, membership.Type, membership.Status, membership.StartDate);
            copy.RestoreLastTrainingDay(membership.LastTrainingDay);
            copy.RestoreOwedFees(membership.OwedFees);
            copy.Version = membership.Version;
            return copy;
        }

        public Task AddAsync(Membership membership, CancellationToken cancellationToken)
        {
            Stored.Add(Copy(membership));
            return Task.CompletedTask;
        }

        public Task RemoveAsync(Guid membershipId, CancellationToken cancellationToken)
        {
            Stored.RemoveAll(membership => membership.Id == membershipId);
            return Task.CompletedTask;
        }

        public Task SaveAsync(Membership membership, CancellationToken cancellationToken)
        {
            return SaveAsync(membership, [], cancellationToken);
        }

        public Task SaveAsync(Membership membership, IReadOnlyList<PendingEvent> pendingEvents, CancellationToken cancellationToken)
        {
            // As the MongoDB driver: a cancelled token stops the save
            cancellationToken.ThrowIfCancellationRequested();
            // As MongoMembershipRepository: only the version the copy was read at is changed (#945)
            if (Stored.Find(stored => stored.Id == membership.Id) is { } current && current.Version != membership.Version)
            {
                throw new ConcurrencyConflictException($"Membership {membership.Id} was saved since version {membership.Version}.");
            }

            membership.Version++;
            Stored.RemoveAll(stored => stored.Id == membership.Id);
            Stored.Add(Copy(membership));
            saved.Add(pendingEvents);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<Guid>> ListMemberIdsAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Joining never lists the memberships.");
        }

        public async Task<Membership?> FindByMemberIdAsync(Guid memberId, CancellationToken cancellationToken)
        {
            // The newest membership is the member's current one (#1041), as MongoMembershipRepository finds it
            Membership? newest = Stored.Where(membership => membership.MemberId == memberId).MaxBy(membership => membership.StartDate);
            Membership? found = null;
            if (newest is not null)
            {
                found = Copy(newest);
            }

            Func<Task>? afterFind = AfterNextFind;
            AfterNextFind = null;
            if (afterFind is not null)
            {
                await afterFind().ConfigureAwait(false);
            }

            return found;
        }
    }
}
