using MembershipService.Application;
using MembershipService.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace MembershipService.IntegrationTests;

/// <summary>
/// The pending events inside the <c>memberships</c> documents (#1032): written in the same save as the change, kept by a later
/// save, and removed one at a time without raising the membership's version.
/// </summary>
public sealed class PendingEventRepositoryTests
{
    private static readonly DateOnly Today = new(2026, 12, 1);

    // A pause covers whole calendar months, from next month at the earliest (#1108)
    private static readonly DateOnly NextMonth = new(2027, 1, 1);

    private static readonly DateOnly LastDayOfNextMonth = new(2027, 1, 31);
    private readonly MongoDbFixture _mongo;
    private readonly MembershipFactory _factory;

    public PendingEventRepositoryTests()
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
    public async Task Save_WithPendingEvents_StoresThemWithTheChange()
    {
        // Arrange
        using IServiceScope scope = _factory.Services.CreateScope();
        IMembershipRepository memberships = scope.ServiceProvider.GetRequiredService<IMembershipRepository>();
        Membership membership = await AddPaidAsync(memberships).ConfigureAwait(false);
        membership.Pause(NextMonth, LastDayOfNextMonth, Today);
        PendingEvent pendingEvent = NewPendingEvent();

        // Act
        await memberships.SaveAsync(membership, [pendingEvent], CancellationToken.None).ConfigureAwait(false);

        // Assert
        IReadOnlyList<PendingEvent> pending = await PendingOfAsync(scope).ConfigureAwait(false);
        Membership? stored = await memberships.FindByMemberIdAsync(membership.MemberId, CancellationToken.None).ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(pending, Does.Contain(pendingEvent));
            Assert.That(stored?.PausedFrom, Is.EqualTo(NextMonth));
        });
    }

    [Test]
    public async Task Save_WithoutPendingEvents_KeepsThoseNotPublishedYet()
    {
        // Arrange: the job hasn't published the pause's event when the member saves again
        using IServiceScope scope = _factory.Services.CreateScope();
        IMembershipRepository memberships = scope.ServiceProvider.GetRequiredService<IMembershipRepository>();
        Membership membership = await AddPaidAsync(memberships).ConfigureAwait(false);
        membership.Pause(NextMonth, LastDayOfNextMonth, Today);
        PendingEvent pendingEvent = NewPendingEvent();
        await memberships.SaveAsync(membership, [pendingEvent], CancellationToken.None).ConfigureAwait(false);
        membership.EndPause(Today);

        // Act
        await memberships.SaveAsync(membership, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(await PendingOfAsync(scope).ConfigureAwait(false), Does.Contain(pendingEvent));
    }

    [Test]
    public async Task Save_ThatIsRefused_StoresNoPendingEvent()
    {
        // Arrange: another request saved the membership since this copy was read (#945)
        using IServiceScope scope = _factory.Services.CreateScope();
        IMembershipRepository memberships = scope.ServiceProvider.GetRequiredService<IMembershipRepository>();
        Membership membership = await AddPaidAsync(memberships).ConfigureAwait(false);
        Membership staleCopy = await memberships.FindByMemberIdAsync(membership.MemberId, CancellationToken.None).ConfigureAwait(false)
            ?? throw new InvalidOperationException("The membership was just added.");
        await memberships.SaveAsync(membership, CancellationToken.None).ConfigureAwait(false);
        staleCopy.Pause(NextMonth, LastDayOfNextMonth, Today);
        PendingEvent pendingEvent = NewPendingEvent();

        // Act
        await Assert.ThatAsync(() => memberships.SaveAsync(staleCopy, [pendingEvent], CancellationToken.None), Throws.TypeOf<ConcurrencyConflictException>())
            .ConfigureAwait(false);

        // Assert
        Assert.That(await PendingOfAsync(scope).ConfigureAwait(false), Does.Not.Contain(pendingEvent));
    }

    [Test]
    public async Task Remove_APendingEvent_LeavesTheOthersAndTheVersion()
    {
        // Arrange
        using IServiceScope scope = _factory.Services.CreateScope();
        IMembershipRepository memberships = scope.ServiceProvider.GetRequiredService<IMembershipRepository>();
        IPendingEventRepository pendingEvents = scope.ServiceProvider.GetRequiredService<IPendingEventRepository>();
        Membership membership = await AddPaidAsync(memberships).ConfigureAwait(false);
        PendingEvent published = NewPendingEvent();
        PendingEvent waiting = NewPendingEvent();
        await memberships.SaveAsync(membership, [published, waiting], CancellationToken.None).ConfigureAwait(false);

        // Act
        await pendingEvents.RemoveAsync(published.Id, CancellationToken.None).ConfigureAwait(false);

        // Assert: the copy read before the removal can still be saved
        IReadOnlyList<PendingEvent> pending = await PendingOfAsync(scope).ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(pending, Does.Not.Contain(published));
            Assert.That(pending, Does.Contain(waiting));
        });
        await Assert.ThatAsync(() => memberships.SaveAsync(membership, CancellationToken.None), Throws.Nothing).ConfigureAwait(false);
    }

    private static async Task<Membership> AddPaidAsync(IMembershipRepository memberships)
    {
        var membership = Membership.Start(Guid.NewGuid(), Today);
        membership.MarkPaid();
        await memberships.AddAsync(membership, CancellationToken.None).ConfigureAwait(false);
        return membership;
    }

    private static PendingEvent NewPendingEvent()
    {
        return new PendingEvent(Guid.NewGuid(), "membership-paused", "{}", "correlation-1");
    }

    private static Task<IReadOnlyList<PendingEvent>> PendingOfAsync(IServiceScope scope)
    {
        return scope.ServiceProvider.GetRequiredService<IPendingEventRepository>().ListAsync(CancellationToken.None);
    }
}
