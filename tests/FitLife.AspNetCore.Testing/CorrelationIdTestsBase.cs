using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NUnit.Framework;

namespace FitLife.AspNetCore.Testing;

/// <summary>
/// The correlation ID case every ASP.NET Core service shares: a request with an <c>X-Correlation-ID</c> header has that
/// ID in the log scope of its log lines (#19). A service's <c>CorrelationIdTests</c> derives from this base and supplies
/// the endpoint and the host setup that differ (#1070).
/// </summary>
/// <typeparam name="TProgram">The service's entry point.</typeparam>
public abstract class CorrelationIdTestsBase<TProgram>
    where TProgram : class
{
    /// <summary>The path the request goes to.</summary>
    protected abstract string Endpoint { get; }

    /// <summary>The ID the request sends and the service's log lines must carry.</summary>
    protected abstract string CorrelationId { get; }

    /// <summary>Creates the service's app with the setup its tests need, e.g. <c>new WebApplicationFactory&lt;Program&gt;()</c>.</summary>
    /// <returns>The factory that starts the service; the test disposes it.</returns>
    protected abstract WebApplicationFactory<TProgram> CreateApp();

    /// <summary>A request with the <c>X-Correlation-ID</c> header is logged in a scope with that ID (#19).</summary>
    [Test]
    [SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "#1070: the five services keep the test name they had before the base class, and test names are sentences (tests/README.md).")]
    public async Task Request_WithCorrelationIdHeader_LogsWithThatIdInTheScope()
    {
        // Arrange
        using var logs = new ScopeCapturingLoggerProvider();
        using WebApplicationFactory<TProgram> app = CreateApp();
        using WebApplicationFactory<TProgram> factory = app.WithWebHostBuilder(host => host
            .UseSetting("Logging:LogLevel:Microsoft.AspNetCore", "Information")
            .ConfigureServices(services => services.AddSingleton<ILoggerProvider>(logs)));
        using HttpClient client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(Endpoint, UriKind.Relative));
        request.Headers.Add("X-Correlation-ID", CorrelationId);

        // Act
        using HttpResponseMessage response = await client.SendAsync(request).ConfigureAwait(false);

        // Assert
        Assert.That(logs.CorrelationIds, Has.Some.EqualTo(CorrelationId));
    }

    // Records the CorrelationId of the scope each log line is written in
    private sealed class ScopeCapturingLoggerProvider : ILoggerProvider, ILogger, ISupportExternalScope
    {
        private readonly ConcurrentQueue<string> _correlationIds = new();
        private IExternalScopeProvider? _scopes;

        public IEnumerable<string> CorrelationIds => _correlationIds;

        public void SetScopeProvider(IExternalScopeProvider scopeProvider)
        {
            _scopes = scopeProvider;
        }

        public ILogger CreateLogger(string categoryName)
        {
            return this;
        }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            return _scopes?.Push(state);
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return true;
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            _scopes?.ForEachScope(
                (scope, ids) =>
                {
                    if (scope is IEnumerable<KeyValuePair<string, object?>> values)
                    {
                        foreach (KeyValuePair<string, object?> value in values)
                        {
                            if (string.Equals(value.Key, "CorrelationId", StringComparison.Ordinal) && value.Value is string id)
                            {
                                ids.Enqueue(id);
                            }
                        }
                    }
                },
                _correlationIds);
        }

        public void Dispose()
        {
            // Nothing to release: the IDs live as long as the test.
        }
    }
}
