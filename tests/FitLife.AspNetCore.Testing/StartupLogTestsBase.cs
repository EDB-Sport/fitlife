using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NUnit.Framework;

namespace FitLife.AspNetCore.Testing;

/// <summary>
/// The startup-log case every service shares: the service logs its name and version when it starts, so every release
/// can be found in Loki. A service's <c>StartupLogTests</c> derives from this base and supplies its name, its version
/// and its app (#1072).
/// </summary>
/// <typeparam name="TProgram">The service's entry point.</typeparam>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "#1072: the services keep the test names they had before the base class, and test names are sentences (tests/README.md).")]
public abstract class StartupLogTestsBase<TProgram>
    where TProgram : class
{
    /// <summary>The service's name as its log lines carry it, e.g. <c>BookingService</c>.</summary>
    protected abstract string ServiceName { get; }

    /// <summary>
    /// The version in the service's .csproj, e.g. <c>0.2.0</c>, read from the assembly version it builds, so a release
    /// that raises the version needs no test change (#1339). The service logs its informational version, a separate attribute.
    /// </summary>
    protected virtual string Version => typeof(TProgram).Assembly.GetName().Version?.ToString(3)
        ?? throw new InvalidOperationException($"{typeof(TProgram).Assembly.GetName().Name} has no assembly version.");

    /// <summary>Creates the service's app with the setup its tests need, e.g. <c>new WebApplicationFactory&lt;Program&gt;()</c>.</summary>
    /// <returns>The factory that starts the service; the test disposes it.</returns>
    protected abstract WebApplicationFactory<TProgram> CreateApp();

    /// <summary>The service logs its name and version when it starts, so every release can be found in Loki.</summary>
    [Test]
    public void Start_LogsServiceNameAndVersion()
    {
        // Arrange
        using var logs = new CapturingLoggerProvider();
        using WebApplicationFactory<TProgram> app = CreateApp();
        using WebApplicationFactory<TProgram> factory = app.WithWebHostBuilder(host => host.ConfigureServices(services => services.AddSingleton<ILoggerProvider>(logs)));

        // Act
        using HttpClient client = factory.CreateClient();

        // Assert
        Assert.That(logs.Messages, Has.Some.Contains(ServiceName).And.Contains(Version));
    }

    private sealed class CapturingLoggerProvider : ILoggerProvider, ILogger
    {
        private readonly ConcurrentQueue<string> _messages = new();

        public IEnumerable<string> Messages => _messages;

        public ILogger CreateLogger(string categoryName)
        {
            return this;
        }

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
            _messages.Enqueue(formatter(state, exception));
        }

        public void Dispose()
        {
            // Nothing to release: the messages live as long as the test.
        }
    }
}
