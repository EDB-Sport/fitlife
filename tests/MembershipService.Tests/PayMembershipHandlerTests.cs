using MembershipService.Application;
using MembershipService.Domain;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace MembershipService.Tests;

/// <summary>A member with Betaling mangler pays the missing fee, and the membership becomes Aktiv (UC18, #250).</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // fresh fakes for every test
public sealed class PayMembershipHandlerTests
{
    private const string AccountId = "account-1";
    private static readonly DateOnly StartDate = new(2026, 11, 24);

    private readonly Member _member = Member.Join(AccountId);
    private readonly FakeMembers _members = new();
    private readonly FakeMemberships _memberships = new();
    private readonly FakePaymentProvider _payments = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero));

    public PayMembershipHandlerTests()
    {
        _members.Stored.Add(_member);
    }

    private PayMembershipHandler Handler()
    {
        return new PayMembershipHandler(
            _members,
            _memberships,
            new MembershipFee(_payments, Options.Create(new MembershipFeeSettings { MonthlyFeeDkk = 350m })),
            _clock,
            NullLogger<PayMembershipHandler>.Instance);
    }

    private void GivenAMembership(MembershipStatus status)
    {
        _memberships.Stored.Add(Membership.Restore(Guid.NewGuid(), _member.Id, MembershipType.Standard, status, StartDate));
    }

    [Test]
    public async Task HandleAsync_WhenNothingIsOwed_DoesNotCharge()
    {
        // Arrange
        GivenAMembership(MembershipStatus.Active);

        // Act
        PayMembershipResult result = await Handler().HandleAsync(new PayMembershipCommand(AccountId), CancellationToken.None);

        // Assert
        Assert.That(result, Is.EqualTo(PayMembershipResult.NothingIsOwed));
        Assert.That(_payments.Charges, Is.Empty);
        Assert.That(_memberships.Saves, Is.Zero);
    }

    [Test]
    public async Task HandleAsync_WhenTheSaveAfterAnAcceptedChargeIsRefused_ReadsAgainAndSavesThePayment()
    {
        // Arrange: a job saves the membership between this request's read and its save (#945)
        GivenAMembership(MembershipStatus.PaymentMissing);
        _payments.DuringCharge = () => _memberships.RefusedSaves = 1;

        // Act
        PayMembershipResult result = await Handler().HandleAsync(new PayMembershipCommand(AccountId), CancellationToken.None);

        // Assert: the provider has charged, so the payment is stored, and charged once
        Assert.That(result, Is.EqualTo(PayMembershipResult.Paid));
        Assert.That(_payments.Charges, Has.Count.EqualTo(1));
        Assert.That(_memberships.Stored.Single().Status, Is.EqualTo(MembershipStatus.Active));
    }

    [Test]
    public async Task HandleAsync_WhileAnotherRequestIsCharging_IsPaymentInProgressAndChargesOnce()
    {
        // Arrange: a second request for the same fee arrives while the provider answers the first (#946)
        GivenAMembership(MembershipStatus.PaymentMissing);
        PayMembershipResult? second = null;
        _payments.DuringChargeAsync = async () =>
            second = await Handler().HandleAsync(new PayMembershipCommand(AccountId), CancellationToken.None).ConfigureAwait(false);

        // Act
        PayMembershipResult first = await Handler().HandleAsync(new PayMembershipCommand(AccountId), CancellationToken.None);

        // Assert
        Assert.That(first, Is.EqualTo(PayMembershipResult.Paid));
        Assert.That(second, Is.EqualTo(PayMembershipResult.PaymentInProgress));
        Assert.That(_payments.Charges, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task HandleAsync_WhenTheMarkIsRefused_ChargesNothing()
    {
        // Arrange: two requests read the membership at once; the other saved its mark first (#945, #946)
        GivenAMembership(MembershipStatus.PaymentMissing);
        _memberships.RefusedSaves = 1;

        // Act
        Func<Task> act = () => Handler().HandleAsync(new PayMembershipCommand(AccountId), CancellationToken.None);

        // Assert: the API answers 409 ConcurrentChange
        await Assert.ThatAsync(act, Throws.TypeOf<ConcurrencyConflictException>()).ConfigureAwait(false);
        Assert.That(_payments.Charges, Is.Empty);
    }

    [Test]
    public async Task HandleAsync_WhenNothingIsOwedOnceTheChargeIsAccepted_IsNotPaid()
    {
        // Arrange: the fee was paid meanwhile, for example after this request's mark had expired (#946)
        GivenAMembership(MembershipStatus.PaymentMissing);
        _payments.DuringCharge = () => _memberships.Stored.Single().MarkPaid();

        // Act
        PayMembershipResult result = await Handler().HandleAsync(new PayMembershipCommand(AccountId), CancellationToken.None);

        // Assert: the extra charge is logged for a person to refund, not reported as paid
        Assert.That(result, Is.EqualTo(PayMembershipResult.NothingIsOwed));
    }

    [Test]
    public async Task HandleAsync_WhenTheChargeIsAccepted_SavesTheMembershipAsActive()
    {
        // Arrange
        GivenAMembership(MembershipStatus.PaymentMissing);

        // Act
        PayMembershipResult result = await Handler().HandleAsync(new PayMembershipCommand(AccountId), CancellationToken.None);

        // Assert
        Assert.That(result, Is.EqualTo(PayMembershipResult.Paid));
        Assert.That(_payments.Charges, Is.EqualTo(new[] { (_member.Id, 350m) }));
        Assert.That(_memberships.Stored.Single().Status, Is.EqualTo(MembershipStatus.Active));
        Assert.That(_memberships.Stored.Single().PaymentStartedAt, Is.Null);
    }

    [Test]
    public async Task HandleAsync_WhenTheChargeIsDeclined_KeepsPaymentMissingWithoutTheMark()
    {
        // Arrange
        GivenAMembership(MembershipStatus.PaymentMissing);
        _payments.Paid = false;

        // Act
        PayMembershipResult result = await Handler().HandleAsync(new PayMembershipCommand(AccountId), CancellationToken.None);

        // Assert
        Assert.That(result, Is.EqualTo(PayMembershipResult.ChargeDeclined));
        Assert.That(_memberships.Stored.Single().Status, Is.EqualTo(MembershipStatus.PaymentMissing));
        Assert.That(_memberships.Stored.Single().PaymentStartedAt, Is.Null, "the member can try again at once");
    }

    [Test]
    public async Task HandleAsync_ForACancelledMembershipWithADeclinedCharge_ChargesItOnce()
    {
        // Arrange: Opsagt with an unpaid monthly charge (#920)
        var membership = Membership.Restore(Guid.NewGuid(), _member.Id, MembershipType.Standard, MembershipStatus.Active, StartDate);
        membership.Cancel(StartDate);
        membership.RegisterDeclinedCharge(new DateOnly(2026, 12, 1));
        await _memberships.SaveAsync(membership, CancellationToken.None);

        // Act
        PayMembershipResult first = await Handler().HandleAsync(new PayMembershipCommand(AccountId), CancellationToken.None);
        PayMembershipResult second = await Handler().HandleAsync(new PayMembershipCommand(AccountId), CancellationToken.None);

        // Assert
        Assert.That(first, Is.EqualTo(PayMembershipResult.Paid));
        Assert.That(second, Is.EqualTo(PayMembershipResult.NothingIsOwed));
        Assert.That(_payments.Charges, Is.EqualTo(new[] { (_member.Id, 350m) }));
        Assert.That(_memberships.Stored.Single().Status, Is.EqualTo(MembershipStatus.Cancelled));
    }

    [Test]
    public async Task HandleAsync_WhenTheMemberCancelsDuringTheCharge_KeepsTheCancellation()
    {
        // Arrange: the provider takes up to 10 seconds, and the member's own request saves meanwhile
        GivenAMembership(MembershipStatus.PaymentMissing);
        _payments.DuringCharge = () => _memberships.Stored.Single().Cancel(StartDate);

        // Act
        PayMembershipResult result = await Handler().HandleAsync(new PayMembershipCommand(AccountId), CancellationToken.None);

        // Assert: the fee is paid, and nothing more is owed
        Assert.That(result, Is.EqualTo(PayMembershipResult.Paid));
        Assert.That(_memberships.Stored.Single().Status, Is.EqualTo(MembershipStatus.Cancelled));
        Assert.That(_memberships.Stored.Single().LastTrainingDay, Is.EqualTo(new DateOnly(2026, 12, 31)));
        Assert.That(_memberships.Stored.Single().RegisterPayment(), Is.EqualTo(PaymentResult.NothingIsOwed));
    }

    [Test]
    public async Task HandleAsync_WhenTheAccountHasNotJoined_IsNotAMember()
    {
        // Act
        PayMembershipResult result = await Handler().HandleAsync(new PayMembershipCommand("account-2"), CancellationToken.None);

        // Assert
        Assert.That(result, Is.EqualTo(PayMembershipResult.NotAMember));
        Assert.That(_payments.Charges, Is.Empty);
    }

    [Test]
    public async Task HandleAsync_WhenTheMemberHasNoMembership_IsNotAMember()
    {
        // Act: the member is stored, the membership is not
        PayMembershipResult result = await Handler().HandleAsync(new PayMembershipCommand(AccountId), CancellationToken.None);

        // Assert
        Assert.That(result, Is.EqualTo(PayMembershipResult.NotAMember));
        Assert.That(_payments.Charges, Is.Empty);
    }

    [Test]
    public async Task HandleAsync_WhenTheRequestIsCancelledDuringTheCharge_StillSavesTheMembershipAsActive()
    {
        // Arrange: the caller goes away after the provider has taken the charge (#544)
        GivenAMembership(MembershipStatus.PaymentMissing);
        using var request = new CancellationTokenSource();
        _payments.DuringCharge = request.Cancel;

        // Act
        PayMembershipResult result = await Handler().HandleAsync(new PayMembershipCommand(AccountId), request.Token);

        // Assert
        Assert.That(result, Is.EqualTo(PayMembershipResult.Paid));
        Assert.That(_memberships.Stored.Single().Status, Is.EqualTo(MembershipStatus.Active));
    }

    [Test]
    public async Task HandleAsync_WhenTheRequestIsCancelledBeforeTheCharge_ChargesNothing()
    {
        // Arrange
        GivenAMembership(MembershipStatus.PaymentMissing);
        using var request = new CancellationTokenSource();
        await request.CancelAsync().ConfigureAwait(false);

        // Act
        Func<Task> act = () => Handler().HandleAsync(new PayMembershipCommand(AccountId), request.Token);

        // Assert
        await Assert.ThatAsync(act, Throws.InstanceOf<OperationCanceledException>()).ConfigureAwait(false);
        Assert.That(_payments.Charges, Is.Empty);
    }

    private sealed class FakePaymentProvider : IPaymentProvider
    {
        public bool Paid { get; set; } = true;

        /// <summary>Runs while the charge is being made, before the provider answers.</summary>
        public Action? DuringCharge { get; set; }

        /// <summary>Runs once, while the first charge is being made, after <see cref="DuringCharge"/>.</summary>
        public Func<Task>? DuringChargeAsync { get; set; }

        public List<(Guid MemberId, decimal AmountDkk)> Charges { get; } = [];

        public async Task<bool> ChargeMembershipFeeAsync(Guid memberId, decimal amountDkk, CancellationToken cancellationToken)
        {
            Charges.Add((memberId, amountDkk));
            DuringCharge?.Invoke();
            if (DuringChargeAsync is { } during)
            {
                // Once: a request it starts that charges too doesn't start another
                DuringChargeAsync = null;
                await during().ConfigureAwait(false);
            }

            return Paid;
        }
    }

    private sealed class FakeMembers : IMemberRepository
    {
        public List<Member> Stored { get; } = [];

        public Task<Member?> FindByAccountIdAsync(string accountId, CancellationToken cancellationToken)
        {
            return Task.FromResult(Stored.Find(member => string.Equals(member.AccountId, accountId, StringComparison.Ordinal)));
        }

        public Task<IReadOnlyList<Member>> FindByIdsAsync(IReadOnlyCollection<Guid> memberIds, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Paying never looks members up by id.");
        }

        public Task SaveAsync(Member member, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Paying never changes a member.");
        }

        public Task<bool> TryAddAsync(Member member, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Paying never adds a member.");
        }
    }

    private sealed class FakeMemberships : IMembershipRepository
    {
        public List<Membership> Stored { get; } = [];

        public int Saves { get; private set; }

        /// <summary>How many of the next saves are refused, as when a job saved the membership since it was read (#945).</summary>
        public int RefusedSaves { get; set; }

        // Copies, as a database does: a change to a membership is stored only when it is saved
        private static Membership Copy(Membership membership)
        {
            var copy = Membership.Restore(membership.Id, membership.MemberId, membership.Type, membership.Status, membership.StartDate);
            copy.RestoreLastTrainingDay(membership.LastTrainingDay);
            copy.RestoreOwedFees(membership.OwedFees);
            copy.RestorePaymentStarted(membership.PaymentStartedAt);
            copy.Version = membership.Version;
            return copy;
        }

        public Task AddAsync(Membership membership, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Paying never adds a membership.");
        }

        public Task RemoveAsync(Guid membershipId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Paying never removes a membership.");
        }

        public Task SaveAsync(Membership membership, IReadOnlyList<PendingEvent> pendingEvents, CancellationToken cancellationToken)
        {
            // Paying raises no integration event (#1032): a save with one is a mistake of the handler
            if (pendingEvents.Count > 0)
            {
                throw new NotSupportedException("Paying saves no event.");
            }

            return SaveAsync(membership, cancellationToken);
        }

        public Task SaveAsync(Membership membership, CancellationToken cancellationToken)
        {
            // As the MongoDB driver: a cancelled token stops the save
            cancellationToken.ThrowIfCancellationRequested();
            if (RefusedSaves > 0)
            {
                RefusedSaves--;
                return Task.FromException(new ConcurrencyConflictException("Saved by a job since it was read."));
            }

            // As the repository: only the version that was read is replaced (#945)
            Membership? stored = Stored.Find(candidate => candidate.Id == membership.Id);
            if (stored is not null && stored.Version != membership.Version)
            {
                return Task.FromException(new ConcurrencyConflictException("Saved by another request since it was read."));
            }

            Saves++;
            membership.Version++;
            Stored.RemoveAll(candidate => candidate.Id == membership.Id);
            Stored.Add(Copy(membership));
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<Guid>> ListMemberIdsAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Paying never lists the memberships.");
        }

        public Task<Membership?> FindByMemberIdAsync(Guid memberId, CancellationToken cancellationToken)
        {
            Membership? stored = Stored.Find(membership => membership.MemberId == memberId);
            if (stored is null)
            {
                return Task.FromResult<Membership?>(null);
            }

            return Task.FromResult<Membership?>(Copy(stored));
        }
    }
}
