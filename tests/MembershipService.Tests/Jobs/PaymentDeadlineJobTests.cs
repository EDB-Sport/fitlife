using FitLife.Messaging.Events;
using MembershipService.Application;
using MembershipService.Domain;
using MembershipService.Jobs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace MembershipService.Tests.Jobs;

/// <summary>The job that announces passed payment deadlines, and where it runs (PaymentDeadline:Enabled, #863).</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // fresh memberships for every test
public sealed class PaymentDeadlineJobTests
{
    private readonly StoredMemberships _memberships = new();
    private readonly RecordingEventPublisher _events = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 8, 0, 30, 0, TimeSpan.Zero));

    [Test]
    public async Task RunOnceAsync_OnDaySeven_PublishesPaymentDeadlinePassed()
    {
        // Arrange
        var membership = Membership.Start(Guid.NewGuid(), new DateOnly(2026, 11, 2));
        membership.MarkPaid();
        membership.RegisterDeclinedCharge(new DateOnly(2026, 12, 1));
        _memberships.Put(membership);
        var services = new ServiceCollection();
        services.AddScoped(_ => new AnnouncePaymentDeadlinesHandler(
            _memberships, _clock, new MembershipEventPublisher(_events, NullLogger<MembershipEventPublisher>.Instance)));
        using ServiceProvider provider = services.BuildServiceProvider();
        using var job = new PaymentDeadlineJob(provider.GetRequiredService<IServiceScopeFactory>(), _clock, NullLogger<PaymentDeadlineJob>.Instance);

        // Act
        await job.RunOnceAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(_events.Published.OfType<PaymentDeadlinePassed>().Select(passed => passed.MemberId), Is.EqualTo(new[] { membership.MemberId.ToString() }));
    }

    [TestCase("true", 1)]
    [TestCase("false", 0)]
    [TestCase(null, 0)]
    public void AddPaymentDeadline_RegistersTheJobOnlyWhenEnabled(string? enabled, int jobs)
    {
        // Arrange
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal) { ["PaymentDeadline:Enabled"] = enabled })
            .Build();
        var services = new ServiceCollection();

        // Act
        services.AddPaymentDeadline(configuration);

        // Assert
        Assert.That(services.Count(descriptor => descriptor.ServiceType == typeof(IHostedService) && descriptor.ImplementationType == typeof(PaymentDeadlineJob)), Is.EqualTo(jobs));
    }
}
