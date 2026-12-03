using BookingService.Application;
using BookingService.Domain;
using BookingService.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace BookingService.Tests.Jobs;

/// <summary>
/// How the hourly membership end run logs a failed run (#1181): MongoDB not ready yet is a warning, as in the other jobs, and
/// any other failure an error.
/// </summary>
public sealed class MembershipEndJobTests
{
    // Only a guard so a broken job fails the test instead of hanging it; the job itself runs on the fake clock
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(10);

    [Test]
    public async Task ExecuteAsync_WhenMongoDbTimesOut_LogsAWarningAndNoError()
    {
        // Arrange
        var logger = new RecordingLogger();
        var firstList = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using MembershipEndJob job = Job(new TimeoutException("MongoDB isn't up yet"), firstList, logger);

        // Act
        await job.StartAsync(CancellationToken.None).ConfigureAwait(false);
        await firstList.Task.WaitAsync(TestTimeout).ConfigureAwait(false);
        await job.StopAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That((logger.Warnings, logger.Errors.Count), Is.EqualTo((1, 0)));
    }

    [Test]
    public async Task ExecuteAsync_WhenTheRunFails_LogsAnError()
    {
        // Arrange
        var logger = new RecordingLogger();
        var firstList = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var failure = new InvalidOperationException("The run failed");
        using MembershipEndJob job = Job(failure, firstList, logger);

        // Act
        await job.StartAsync(CancellationToken.None).ConfigureAwait(false);
        await firstList.Task.WaitAsync(TestTimeout).ConfigureAwait(false);
        await job.StopAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That((logger.Warnings, logger.Errors.Single()), Is.EqualTo((0, failure)));
    }

    // A job whose first list of ended memberships throws the failure, and says when it was asked
    private static MembershipEndJob Job(Exception failure, TaskCompletionSource firstList, ILogger<MembershipEndJob> logger)
    {
        var cancelledMemberships = new Mock<ICancelledMembershipRepository>();
        cancelledMemberships
            .Setup(repository => repository.ListEndedAsync(It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                firstList.TrySetResult();
                return Task.FromException<IReadOnlyList<CancelledMembership>>(failure);
            });
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero));
        ServiceProvider services = new ServiceCollection()
            .AddSingleton(cancelledMemberships.Object)
            .AddSingleton(Mock.Of<IClassSessionRepository>())
            .AddSingleton<TimeProvider>(clock)
            .AddScoped<EndCancelledMembershipsHandler>()
            .BuildServiceProvider();
        return new MembershipEndJob(services.GetRequiredService<IServiceScopeFactory>(), clock, logger);
    }

    /// <summary>Keeps the exception of every error log line and counts the warnings.</summary>
    private sealed class RecordingLogger : ILogger<MembershipEndJob>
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
            else if (logLevel == LogLevel.Warning)
            {
                Warnings++;
            }
        }
    }
}
