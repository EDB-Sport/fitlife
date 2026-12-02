using MembershipService.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace MembershipService.IntegrationTests;

/// <summary>
/// A save replaces only the membership it read (#945): a job that read a membership before the member paid can't write the old
/// state back over the payment.
/// </summary>
public sealed class MembershipVersionRepositoryTests
{
    private static readonly DateOnly Today = new(2026, 12, 1);
    private readonly MongoDbFixture _mongo;
    private readonly MembershipFactory _factory;

    public MembershipVersionRepositoryTests()
    {
        _mongo = new MongoDbFixture();
        _factory = new MembershipFactory(_mongo);
    }

    [OneTimeSetUp]
    public async Task StartMongoDb()
    {
        await _mongo.StartAsync().ConfigureAwait(false);
    }

    [OneTimeTearDown]
    public async Task Stop()
    {
        await _factory.DisposeAsync().ConfigureAwait(false);
        await _mongo.DisposeAsync().ConfigureAwait(false);
    }

    [Test]
    public async Task Save_ACopyReadBeforeAnotherSave_IsRefusedAndTheFirstChangeIsKept()
    {
        // Arrange: a job reads a membership with Betaling mangler, then the member pays and it is saved Aktiv
        IMembershipRepository memberships = _factory.Services.GetRequiredService<IMembershipRepository>();
        var membership = Membership.Start(Guid.NewGuid(), Today);
        await memberships.AddAsync(membership, CancellationToken.None).ConfigureAwait(false);
        Membership jobCopy = await ReadAsync(memberships, membership.MemberId).ConfigureAwait(false);
        Membership paymentCopy = await ReadAsync(memberships, membership.MemberId).ConfigureAwait(false);
        paymentCopy.RegisterPayment();
        await memberships.SaveAsync(paymentCopy, CancellationToken.None).ConfigureAwait(false);
        jobCopy.CheckPaymentDeadline(Today.AddDays(Membership.PaymentDeadlineDays));

        // Act & Assert
        await Assert.ThatAsync(() => memberships.SaveAsync(jobCopy, CancellationToken.None), Throws.TypeOf<ConcurrencyConflictException>()).ConfigureAwait(false);
        Membership? stored = await memberships.FindByMemberIdAsync(membership.MemberId, CancellationToken.None).ConfigureAwait(false);
        Assert.That(stored?.Status, Is.EqualTo(MembershipStatus.Active));
    }

    [Test]
    public async Task Save_TwiceFromOneCopy_IsStoredBothTimes()
    {
        // Arrange: a handler that saves, changes and saves again (the monthly charge) holds the version it saved
        IMembershipRepository memberships = _factory.Services.GetRequiredService<IMembershipRepository>();
        var membership = Membership.Start(Guid.NewGuid(), Today);
        membership.MarkPaid();
        await memberships.AddAsync(membership, CancellationToken.None).ConfigureAwait(false);
        Membership copy = await ReadAsync(memberships, membership.MemberId).ConfigureAwait(false);
        copy.TryStartMonthlyCharge(new DateOnly(2027, 1, 1));
        await memberships.SaveAsync(copy, CancellationToken.None).ConfigureAwait(false);
        copy.RegisterDeclinedCharge(new DateOnly(2027, 1, 1));

        // Act
        await memberships.SaveAsync(copy, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Membership? stored = await memberships.FindByMemberIdAsync(membership.MemberId, CancellationToken.None).ConfigureAwait(false);
        Assert.That(stored?.Status, Is.EqualTo(MembershipStatus.PaymentMissing));
    }

    [Test]
    public async Task Save_ADocumentStoredWithoutAVersion_ReadsAsVersionZeroAndIsStored()
    {
        // Arrange: a membership stored before #945 has no Version element
        IMembershipRepository memberships = _factory.Services.GetRequiredService<IMembershipRepository>();
        var membership = Membership.Start(Guid.NewGuid(), Today);
        await memberships.AddAsync(membership, CancellationToken.None).ConfigureAwait(false);
        await _mongo.RunScriptAsync($"db.getSiblingDB('membership').memberships.updateOne({{ MemberId: UUID('{membership.MemberId}') }}, {{ $unset: {{ Version: '' }} }})")
            .ConfigureAwait(false);
        Membership copy = await ReadAsync(memberships, membership.MemberId).ConfigureAwait(false);
        copy.MarkPaid();

        // Act
        await memberships.SaveAsync(copy, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Membership? stored = await memberships.FindByMemberIdAsync(membership.MemberId, CancellationToken.None).ConfigureAwait(false);
        Assert.That(stored?.Status, Is.EqualTo(MembershipStatus.Active));
    }

    private static async Task<Membership> ReadAsync(IMembershipRepository memberships, Guid memberId)
    {
        Membership? found = await memberships.FindByMemberIdAsync(memberId, CancellationToken.None).ConfigureAwait(false);
        Assert.That(found, Is.Not.Null);
        return found ?? throw new AssertionException("The membership was not stored.");
    }
}
