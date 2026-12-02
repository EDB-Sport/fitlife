using System.Collections.Concurrent;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace BookingService.IntegrationTests;

/// <summary>BookingService writes one line per finished request, with the route template and never the path (#976).</summary>
public sealed class RequestLogTests
{
    [Test]
    public async Task Request_Finished_LogsOneLineWithTheRouteTemplate()
    {
        // Arrange
        using var logs = new RequestLogProvider();
        using var app = new WebApplicationFactory<Program>();
        using WebApplicationFactory<Program> factory = app.WithWebHostBuilder(host => host.ConfigureServices(services => services.AddSingleton<ILoggerProvider>(logs)));
        using HttpClient client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Delete, new Uri("/class-sessions/3f2b8c1e-9a44-4d0e-8f3a-1c6b2d7e9a10/reservations/mine", UriKind.Relative));

        // Act: no token, so the answer is 401
        using HttpResponseMessage response = await client.SendAsync(request).ConfigureAwait(false);

        // Assert
        Assert.That(logs.Lines, Has.One.StartsWith("RequestFinished DELETE class-sessions/{id:guid}/reservations/mine 401 "));
    }

    // Records the request log's lines only
    private sealed class RequestLogProvider : ILoggerProvider, ILogger
    {
        private readonly ConcurrentQueue<string> _lines = new();

        public IEnumerable<string> Lines => _lines;

        public ILogger CreateLogger(string categoryName)
        {
            if (string.Equals(categoryName, "FitLife.Correlation.RequestLogMiddleware", StringComparison.Ordinal))
            {
                return this;
            }

            return Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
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
            _lines.Enqueue(formatter(state, exception));
        }

        public void Dispose()
        {
            // Nothing to release: the lines live as long as the test.
        }
    }
}
