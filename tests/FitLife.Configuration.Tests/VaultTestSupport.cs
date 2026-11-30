using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Time.Testing;

namespace FitLife.Configuration.Tests;

/// <summary>The settings, answers and fake Vault that the tests in this project share.</summary>
internal static class VaultTestSupport
{
    internal const string SecretJson = """
        {
          "data": {
            "data": {
              "MongoDb:Password": "db-secret",
              "RabbitMq:Username": "fitlife",
              "Jwt:SigningKey": "signing-key"
            },
            "metadata": { "version": 1 }
          }
        }
        """;

    internal static ConfigurationManager Settings(params (string Key, string Value)[] values)
    {
        var configuration = new ConfigurationManager();
        configuration.AddInMemoryCollection(values.Select(value => new KeyValuePair<string, string?>(value.Key, value.Value)));
        return configuration;
    }

    internal static ConfigurationManager VaultSettings()
    {
        return Settings(("Vault:Address", "http://vault:8200"), ("Vault:Token", "root-token"), ("Vault:Path", "booking-svc"));
    }

    internal static HttpResponseMessage Answer(HttpStatusCode status, string json = "{}")
    {
        return new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }

    // Moves the fake clock on by one second, each time after the code has sent its next request, until the load has
    // finished. No test waits in real time.
    internal static async Task RunWithClockAsync(Task load, FakeTimeProvider time, FakeVault vault)
    {
        for (int second = 0; second < 600 && !load.IsCompleted; second++)
        {
            await AdvanceAfterRequestAsync(load, time, vault).ConfigureAwait(false);
        }

        await load.ConfigureAwait(false);
    }

    // Lets the load retry a few times, stops it, then moves the clock to the end of the wait so a load that ignored
    // the stop still finishes. Returns the exception the load ended with, or null when it succeeded.
    internal static async Task<Exception?> StopAfterRetriesAsync(
        Task load, FakeTimeProvider time, FakeVault vault, CancellationTokenSource stopping)
    {
        for (int retry = 0; retry < 3; retry++)
        {
            await AdvanceAfterRequestAsync(load, time, vault).ConfigureAwait(false);
        }

        await stopping.CancelAsync().ConfigureAwait(false);

        for (int second = 0; second < 70 && !load.IsCompleted; second++)
        {
            time.Advance(TimeSpan.FromSeconds(1));
            for (int spin = 0; spin < 100_000 && !load.IsCompleted; spin++)
            {
                await Task.Yield();
            }
        }

        try
        {
            await load.ConfigureAwait(false);
            return null;
        }
        catch (OperationCanceledException exception)
        {
            return exception;
        }
        catch (InvalidOperationException exception)
        {
            return exception;
        }
    }

    // One clock tick, then yields until the load sends its next request or ends.
    private static async Task AdvanceAfterRequestAsync(Task load, FakeTimeProvider time, FakeVault vault)
    {
        int sent = vault.Requests.Count;
        time.Advance(TimeSpan.FromSeconds(1));
        for (int spin = 0; spin < 100_000 && !load.IsCompleted && vault.Requests.Count == sent; spin++)
        {
            await Task.Yield();
        }
    }

    internal sealed record SentRequest(HttpMethod Method, Uri? Uri, string? Token);

    // Answers each request with the response the test gives, and keeps what was sent. From hangFrom to hangUntil
    // it accepts the request and never answers.
    internal sealed class FakeVault(Func<int, HttpResponseMessage> answer, int hangFrom = int.MaxValue, int hangUntil = int.MaxValue)
        : HttpMessageHandler
    {
        public ConcurrentQueue<SentRequest> Requests { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string? token = null;
            if (request.Headers.TryGetValues("X-Vault-Token", out IEnumerable<string>? values))
            {
                token = values.Single();
            }

            Requests.Enqueue(new SentRequest(request.Method, request.RequestUri, token));
            if (Requests.Count >= hangFrom && Requests.Count <= hangUntil)
            {
                // Accepts the request and never replies: only the caller's cancellation ends it
                var never = new TaskCompletionSource<HttpResponseMessage>();
                using CancellationTokenRegistration registration = cancellationToken.Register(() => never.TrySetCanceled(cancellationToken));
                return await never.Task.ConfigureAwait(false);
            }

            return answer(Requests.Count);
        }
    }
}
