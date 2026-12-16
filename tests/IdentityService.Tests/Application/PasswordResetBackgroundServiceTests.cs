using IdentityService.Application;
using IdentityService.Domain;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace IdentityService.Tests.Application;

/// <summary>
/// Glemt adgangskode (#1097) answers before the Nulstillingslink is made and mailed, so the answer time doesn't show who is a
/// member: <see cref="PendingPasswordResets"/> keeps each request, and <see cref="PasswordResetBackgroundService"/> handles
/// them in order. A request that fails is logged, with no address, and the next is still handled.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // fresh mocks for every test, so no call counts carry over
public sealed class PasswordResetBackgroundServiceTests
{
    private const string FailingEmail = "anna@fitlife.example";
    private const string Email = "bo@fitlife.example";

    private readonly Mock<IAccountRepository> _accounts = new();
    private readonly Mock<IPasswordResetMailSender> _mail = new();
    private readonly CapturingLogger<PasswordResetBackgroundService> _serviceLogger = new();
    private readonly CapturingLogger<PendingPasswordResets> _pendingLogger = new();

    [Test]
    public async Task Run_WhenARequestFails_LogsAWarningWithoutTheAddressAndHandlesTheNextOne()
    {
        // Arrange: the database fails for Anna's request; Bo's comes after it
        _accounts.Setup(accounts => accounts.FindByEmailAsync(FailingEmail, It.IsAny<CancellationToken>())).ThrowsAsync(new TimeoutException("the database is down"));
        _accounts.Setup(accounts => accounts.FindByEmailAsync(Email, It.IsAny<CancellationToken>())).ReturnsAsync(Account.Create(Email, "made-up-hash"));
        var mailed = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _mail.Setup(mail => mail.SendAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback<string, string, CancellationToken>((email, _, _) => mailed.TrySetResult(email))
            .Returns(Task.CompletedTask);
        var pending = new PendingPasswordResets(_pendingLogger);
        await using ServiceProvider provider = Services();
        using var service = new PasswordResetBackgroundService(pending, provider.GetRequiredService<IServiceScopeFactory>(), _serviceLogger);
        await service.StartAsync(CancellationToken.None).ConfigureAwait(false);

        // Act
        pending.Add(new CreatePasswordResetLinkCommand(FailingEmail));
        pending.Add(new CreatePasswordResetLinkCommand(Email));
        string mailedTo = await mailed.Task.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
        await service.StopAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(mailedTo, Is.EqualTo(Email));
        LogLine warning = _serviceLogger.Lines.Single(line => line.Level == LogLevel.Warning);
        Assert.That(warning.Exception, Is.TypeOf<TimeoutException>());
        Assert.That(warning.Text, Does.Not.Contain(FailingEmail));
    }

    [Test]
    public void Add_WhenFull_DropsTheRequestAndLogsAWarningWithoutTheAddress()
    {
        // Arrange: room for one request, and nothing reads it
        var pending = new PendingPasswordResets(_pendingLogger, capacity: 1);
        pending.Add(new CreatePasswordResetLinkCommand(Email));

        // Act: throws nothing, so the answer stays the same
        pending.Add(new CreatePasswordResetLinkCommand(FailingEmail));

        // Assert
        LogLine warning = _pendingLogger.Lines.Single(line => line.Level == LogLevel.Warning);
        Assert.That(warning.Text, Does.Contain("PasswordResetDropped").And.Not.Contain(FailingEmail));
    }

    private ServiceProvider Services()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(_accounts.Object);
        services.AddSingleton(new Mock<IPasswordResetLinkRepository>().Object);
        services.AddSingleton(_mail.Object);
        services.AddSingleton<TimeProvider>(new FakeTimeProvider());
        services.AddScoped<CreatePasswordResetLinkHandler>();
        return services.BuildServiceProvider();
    }

    private sealed record LogLine(LogLevel Level, string Text, Exception? Exception);

    // Every line with its level, and its text with the values of every property, so an address in any of them shows
    private sealed class CapturingLogger<T> : ILogger<T>
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<LogLine> _lines = new();

        public IReadOnlyCollection<LogLine> Lines => _lines;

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
            string values = string.Empty;
            if (state is IEnumerable<KeyValuePair<string, object?>> properties)
            {
                values = string.Join(' ', properties.Select(property => $"{property.Key}={property.Value}"));
            }

            _lines.Enqueue(new LogLine(logLevel, $"{formatter(state, exception)} {values}", exception));
        }
    }
}
