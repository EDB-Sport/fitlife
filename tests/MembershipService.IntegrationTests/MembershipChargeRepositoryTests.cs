using MembershipService.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace MembershipService.IntegrationTests;

/// <summary>What the monthly charge needs from MongoDB: the charged month is stored, and every member is listed (#753).</summary>
public sealed class MembershipChargeRepositoryTests
{
    private readonly MongoDbFixture _mongo;
    private readonly MembershipFactory _factory;

    public MembershipChargeRepositoryTests()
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
    public async Task Save_AChargedMembership_ReadsTheChargedMonthBack()
    {
        // Arrange
        IMembershipRepository memberships = _factory.Services.GetRequiredService<IMembershipRepository>();
        var membership = Membership.Start(Guid.NewGuid(), new DateOnly(2026, 11, 24));
        membership.MarkPaid();
        await memberships.AddAsync(membership, CancellationToken.None).ConfigureAwait(false);
        membership.TryStartMonthlyCharge(new DateOnly(2026, 12, 1));

        // Act
        await memberships.SaveAsync(membership, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Membership? found = await memberships.FindByMemberIdAsync(membership.MemberId, CancellationToken.None).ConfigureAwait(false);
        Assert.That(found?.LastCharge, Is.EqualTo(new MembershipCharge(new DateOnly(2026, 12, 1))));
    }

    [Test]
    public async Task Save_ACancelledMembershipWithADeclinedCharge_ReadsTheOwedFeeBack()
    {
        // Arrange
        IMembershipRepository memberships = _factory.Services.GetRequiredService<IMembershipRepository>();
        var membership = Membership.Start(Guid.NewGuid(), new DateOnly(2026, 11, 24));
        membership.MarkPaid();
        await memberships.AddAsync(membership, CancellationToken.None).ConfigureAwait(false);
        membership.Cancel(new DateOnly(2026, 11, 28));
        membership.RegisterDeclinedCharge(new DateOnly(2026, 12, 1));

        // Act
        await memberships.SaveAsync(membership, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Membership? found = await memberships.FindByMemberIdAsync(membership.MemberId, CancellationToken.None).ConfigureAwait(false);
        Assert.That(found?.OwedFees, Is.EqualTo(1));
    }

    [Test]
    public async Task Save_AnAnnouncedPaymentDeadline_ReadsItBack()
    {
        // Arrange (#863)
        IMembershipRepository memberships = _factory.Services.GetRequiredService<IMembershipRepository>();
        var membership = Membership.Start(Guid.NewGuid(), new DateOnly(2026, 11, 24));
        membership.MarkPaid();
        await memberships.AddAsync(membership, CancellationToken.None).ConfigureAwait(false);
        membership.RegisterDeclinedCharge(new DateOnly(2026, 12, 1));
        membership.CheckPaymentDeadline(new DateOnly(2026, 12, 8));

        // Act
        await memberships.SaveAsync(membership, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Membership? found = await memberships.FindByMemberIdAsync(membership.MemberId, CancellationToken.None).ConfigureAwait(false);
        Assert.That((found?.PaymentMissingSince, found?.PaymentDeadlineAnnounced), Is.EqualTo(((DateOnly?)new DateOnly(2026, 12, 1), (bool?)true)));
    }

    [Test]
    public async Task Save_AStartedPayment_ReadsTheMarkBack()
    {
        // Arrange (#946)
        IMembershipRepository memberships = _factory.Services.GetRequiredService<IMembershipRepository>();
        var membership = Membership.Start(Guid.NewGuid(), new DateOnly(2026, 11, 24));
        await memberships.AddAsync(membership, CancellationToken.None).ConfigureAwait(false);
        var startedAt = new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);
        membership.StartPayment(startedAt);

        // Act
        await memberships.SaveAsync(membership, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Membership? found = await memberships.FindByMemberIdAsync(membership.MemberId, CancellationToken.None).ConfigureAwait(false);
        Assert.That(found?.PaymentStartedAt, Is.EqualTo(startedAt));
    }

    [Test]
    public async Task Find_AMembershipThatWasNeverCharged_HasNoCharge()
    {
        // Arrange: as every membership stored before the monthly charge
        IMembershipRepository memberships = _factory.Services.GetRequiredService<IMembershipRepository>();
        var membership = Membership.Start(Guid.NewGuid(), new DateOnly(2026, 11, 24));
        await memberships.AddAsync(membership, CancellationToken.None).ConfigureAwait(false);

        // Act
        Membership? found = await memberships.FindByMemberIdAsync(membership.MemberId, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(found, Is.Not.Null);
        Assert.That(found?.LastCharge, Is.Null);
    }

    [Test]
    public async Task ListMemberIds_ReturnsTheMemberOfEveryMembership()
    {
        // Arrange
        IMembershipRepository memberships = _factory.Services.GetRequiredService<IMembershipRepository>();
        var first = Membership.Start(Guid.NewGuid(), new DateOnly(2026, 11, 24));
        var second = Membership.Start(Guid.NewGuid(), new DateOnly(2026, 11, 24));
        await memberships.AddAsync(first, CancellationToken.None).ConfigureAwait(false);
        await memberships.AddAsync(second, CancellationToken.None).ConfigureAwait(false);

        // Act
        IReadOnlyList<Guid> memberIds = await memberships.ListMemberIdsAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert: the other tests of this fixture store memberships too
        Assert.That(memberIds, Is.SupersetOf(new[] { first.MemberId, second.MemberId }));
    }
}
