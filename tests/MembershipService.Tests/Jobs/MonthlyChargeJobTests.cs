using MembershipService.Application;
using MembershipService.Domain;
using MembershipService.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace MembershipService.Tests.Jobs;

/// <summary>The job that runs the monthly charge, once an hour on the injected clock (UC18, #753).</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // every test starts at the same time, with fresh memberships
public sealed class MonthlyChargeJobTests
{
    // Only a guard so a broken job fails the test instead of hanging it; the job itself runs on the fake clock
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(10);

    private readonly StoredMemberships _memberships = new();
    private readonly Mock<IPaymentProvider> _payments = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 1, 0, 30, 0, TimeSpan.Zero));
    private readonly RecordingLogger _logger = new();

    [Test]
    public async Task RunOnceAsync_OnTheChargeDay_ChargesAnActiveMembership()
    {
        // Arrange
        Task charged = GivenAnActiveMembership();
        using ServiceProvider services = Services();
        using MonthlyChargeJob job = Job(services);

        // Act
        await job.RunOnceAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(charged.IsCompleted, Is.True);
    }

    [Test]
    public async Task ExecuteAsync_AfterOneInterval_RunsAgainOnTheInjectedClock()
    {
        // Arrange: a membership that is stored after the first run is only charged by a second run
        Task first = GivenAnActiveMembership();
        using ServiceProvider services = Services();
        using MonthlyChargeJob job = Job(services);
        await job.StartAsync(CancellationToken.None).ConfigureAwait(false);
        await first.WaitAsync(TestTimeout).ConfigureAwait(false);
        Task second = GivenAnActiveMembership();

        // Act
        _clock.Advance(MonthlyChargeJob.Interval);

        // Assert
        await Assert.ThatAsync(() => second.WaitAsync(TestTimeout), Throws.Nothing).ConfigureAwait(false);
        await job.StopAsync(CancellationToken.None).ConfigureAwait(false);
    }

    [Test]
    public async Task ExecuteAsync_WhenARunFails_LogsAnErrorAndRunsAgain()
    {
        // Arrange
        var failure = new InvalidOperationException("The connection to MongoDB broke.");
        _memberships.FirstListFailure = failure;
        Task charged = GivenAnActiveMembership();
        using ServiceProvider services = Services();
        using MonthlyChargeJob job = Job(services);
        await job.StartAsync(CancellationToken.None).ConfigureAwait(false);
        await _memberships.FirstList.WaitAsync(TestTimeout).ConfigureAwait(false);

        // Act
        _clock.Advance(MonthlyChargeJob.Interval);
        await charged.WaitAsync(TestTimeout).ConfigureAwait(false);

        // Assert
        await job.StopAsync(CancellationToken.None).ConfigureAwait(false);
        Assert.That(_logger.Errors, Is.EqualTo(new[] { failure }));
    }

    [Test]
    public async Task ExecuteAsync_WhenMongoDbTimesOut_LogsAWarningAndNoError()
    {
        // Arrange
        _memberships.FirstListFailure = new TimeoutException();
        using ServiceProvider services = Services();
        using MonthlyChargeJob job = Job(services);

        // Act
        await job.StartAsync(CancellationToken.None).ConfigureAwait(false);
        await _memberships.FirstList.WaitAsync(TestTimeout).ConfigureAwait(false);
        await job.StopAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_logger.Warnings, Is.EqualTo(1));
            Assert.That(_logger.Errors, Is.Empty);
        });
    }

    [Test]
    public async Task ExecuteAsync_WhenARunIsCancelled_StopsTheJob()
    {
        // Arrange: stopping the service cancels the run, and that must still end the job
        _memberships.FirstListFailure = new OperationCanceledException();
        using ServiceProvider services = Services();
        using MonthlyChargeJob job = Job(services);

        // Act
        await job.StartAsync(CancellationToken.None).ConfigureAwait(false);
        await _memberships.FirstList.WaitAsync(TestTimeout).ConfigureAwait(false);

        // Assert
        await Assert.ThatAsync(() => (job.ExecuteTask ?? Task.CompletedTask).WaitAsync(TestTimeout), Throws.InstanceOf<OperationCanceledException>()).ConfigureAwait(false);
    }

    /// <summary>Stores an active membership; the task completes when it is charged.</summary>
    private Task GivenAnActiveMembership()
    {
        var membership = Membership.Start(Guid.NewGuid(), new DateOnly(2026, 11, 24));
        membership.MarkPaid();
        var charged = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _payments.Setup(payments => payments.ChargeMembershipFeeAsync(membership.MemberId, 350m, It.IsAny<CancellationToken>()))
            .Callback(() => charged.TrySetResult())
            .ReturnsAsync(true);
        _memberships.Put(membership);
        return charged.Task;
    }

    private ServiceProvider Services()
    {
        var services = new ServiceCollection();
        services.AddScoped(_ => new ChargeMonthlyFeeHandler(
            _memberships,
            new MembershipFee(_payments.Object, Options.Create(new MembershipFeeSettings { MonthlyFeeDkk = 350m })),
            _clock,
            new MembershipEventPublisher(new RecordingEventPublisher(), Mock.Of<ILogger<MembershipEventPublisher>>())));
        return services.BuildServiceProvider();
    }

    private MonthlyChargeJob Job(ServiceProvider services)
    {
        return new MonthlyChargeJob(services.GetRequiredService<IServiceScopeFactory>(), _clock, _logger);
    }

    /// <summary>Keeps the exception of every error log line and counts the warnings.</summary>
    private sealed class RecordingLogger : ILogger<MonthlyChargeJob>
    {
        public List<Exception?> Errors { get; } = [];

        public int Warnings { get; private set; }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return true;
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Error)
            {
                Errors.Add(exception);
            }

            if (logLevel == LogLevel.Warning)
            {
                Warnings++;
            }
        }
    }
}
