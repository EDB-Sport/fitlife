using MembershipService.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace MembershipService.IntegrationTests;

/// <summary>
/// A member who joins again after Afsluttet has an ended and a new membership (#1041): the newest is the current one, and the
/// jobs, which read the current one, see the member once.
/// </summary>
public sealed class MembershipHistoryRepositoryTests
{
    private static readonly DateOnly Joined = new(2026, 11, 2);
    private static readonly DateOnly JoinedAgain = new(2027, 2, 1);
    private readonly MongoDbFixture _mongo;
    private readonly MembershipFactory _factory;

    public MembershipHistoryRepositoryTests()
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
    public async Task FindByMemberId_WithAnEndedAndANewMembership_FindsTheNewOne()
    {
        // Arrange: the ended membership is stored first, as when the member joins again
        IMembershipRepository memberships = _factory.Services.GetRequiredService<IMembershipRepository>();
        var memberId = Guid.NewGuid();
        await memberships.AddAsync(Ended(memberId), CancellationToken.None).ConfigureAwait(false);
        var again = Membership.Start(memberId, JoinedAgain);
        await memberships.AddAsync(again, CancellationToken.None).ConfigureAwait(false);

        // Act
        Membership? found = await memberships.FindByMemberIdAsync(memberId, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(found?.Id, Is.EqualTo(again.Id));
    }

    [Test]
    public async Task ListMemberIds_WithAnEndedAndANewMembership_ListsTheMemberOnce()
    {
        // Arrange
        IMembershipRepository memberships = _factory.Services.GetRequiredService<IMembershipRepository>();
        var memberId = Guid.NewGuid();
        await memberships.AddAsync(Ended(memberId), CancellationToken.None).ConfigureAwait(false);
        await memberships.AddAsync(Membership.Start(memberId, JoinedAgain), CancellationToken.None).ConfigureAwait(false);

        // Act
        IReadOnlyList<Guid> memberIds = await memberships.ListMemberIdsAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(memberIds.Count(id => id == memberId), Is.EqualTo(1));
    }

    // Cancelled on the day it started: Afsluttet from the first day of the month after next
    private static Membership Ended(Guid memberId)
    {
        var membership = Membership.Start(memberId, Joined);
        membership.MarkPaid();
        membership.Cancel(Joined);
        return membership;
    }
}
