using System.Collections.Concurrent;
using System.Net;
using System.Text;
using FitLife.Contracts.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using NotificationService.Clients;

namespace NotificationService.Tests.Clients;

/// <summary>
/// Notification asks Training who a personlig træner's members are, for a Notifikation the trainer sends (#1118): Training's
/// <c>GET /training-programs</c> with the trainer's own token lists only that trainer's PT-forløb. The real registration,
/// with a stub handler in place of Training and shorter resilience delays.
/// </summary>
public sealed class TrainingClientTests
{
    private const string BearerToken = "the-trainers-own-token";
    private static readonly Guid Anna = Guid.Parse("7d0f6c1a-2b3c-4d5e-8f90-a1b2c3d4e5f6");
    private static readonly Guid Carl = Guid.Parse("9f2b8e3c-4d5e-4f6a-8b12-c3d4e5f6a7b8");

    // Every answer the stub gave in the current test, so the fake can't drift from Training's contract (#522)
    private static readonly ConcurrentQueue<FakeAnswer> Served = new();

    [TearDown]
    public void TheFakesAnswers_AreInTrainingsContract()
    {
        IReadOnlyList<string> missing = OpenApiContracts.Missing("trainingservice", Served);
        Served.Clear();
        Assert.That(missing, Is.Empty, "The stub answers with something contracts/openapi/trainingservice.json doesn't have.");
    }

    [Test]
    public async Task ListTrainersMembersAsync_WhenTrainingAnswers200_ReturnsEachMemberAndWhetherTheirPtForloebIsActive()
    {
        // Arrange
        using var training = new StubTraining(HttpStatusCode.OK);
        using ServiceProvider services = Services(training);

        // Act
        TrainersMembers result = await List(services).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsUnavailable, Is.False);
            Assert.That(result.Members, Is.EqualTo(new[] { new TrainersMember(Anna, Active: true), new TrainersMember(Carl, Active: false) }));
        });
    }

    [Test]
    public async Task ListTrainersMembersAsync_AsksForTheTrainingProgramsWithTheTrainersToken()
    {
        // Arrange
        using var training = new StubTraining(HttpStatusCode.OK);
        using ServiceProvider services = Services(training);

        // Act
        await List(services).ConfigureAwait(false);

        // Assert: Training answers only the token's own PT-forløb, so the trainer's token decides whose members they are
        Assert.Multiple(() =>
        {
            Assert.That(training.Path, Is.EqualTo("/training-programs"));
            Assert.That(training.Authorization, Is.EqualTo($"Bearer {BearerToken}"));
        });
    }

    [Test]
    public async Task ListTrainersMembersAsync_WhenTrainingKeepsAnswering500_ReturnsUnavailable()
    {
        // Arrange
        using var training = new StubTraining(HttpStatusCode.InternalServerError);
        using ServiceProvider services = Services(training);

        // Act
        TrainersMembers result = await List(services).ConfigureAwait(false);

        // Assert
        Assert.That(result.IsUnavailable, Is.True);
    }

    [TestCase("not json")]
    [TestCase("null")]
    [TestCase("""[{"trainerId": "5b1e2c3d-4f5a-4b6c-8d7e-9f0a1b2c3d4e", "active": true}]""")] // no memberId: it must not become Guid.Empty
    public async Task ListTrainersMembersAsync_WhenTheAnswerCannotBeRead_ReturnsUnavailable(string body)
    {
        // Arrange
        using var training = new StubTraining(HttpStatusCode.OK) { Body = body };
        using ServiceProvider services = Services(training);

        // Act
        TrainersMembers result = await List(services).ConfigureAwait(false);

        // Assert
        Assert.That(result.IsUnavailable, Is.True);
    }

    [Test]
    public async Task ListTrainersMembersAsync_WhenTrainingCannotBeReached_ReturnsUnavailable()
    {
        // Arrange
        using var training = new StubTraining(HttpStatusCode.OK) { CannotBeReached = true };
        using ServiceProvider services = Services(training);

        // Act
        TrainersMembers result = await List(services).ConfigureAwait(false);

        // Assert
        Assert.That(result.IsUnavailable, Is.True);
    }

    [Test]
    public void AddTrainingClient_WithItsDefaults_GivesTheTrainingClient()
    {
        // Arrange: the resilience settings are required, as Membership's are (#991)
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                [TrainingClient.BaseUrlConfigurationKey] = "https://training.test",
                [$"{TrainingClientRegistration.ResilienceConfigurationKey}:Retry:MaxRetryAttempts"] = "1",
            })
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton(configuration);
        services.AddTrainingClient();
        using ServiceProvider provider = services.BuildServiceProvider();

        // Act
        ITrainingClient client = provider.GetRequiredService<ITrainingClient>();

        // Assert
        Assert.That(client, Is.InstanceOf<TrainingClient>());
    }

    private static Task<TrainersMembers> List(ServiceProvider services)
    {
        return services.GetRequiredService<ITrainingClient>().ListTrainersMembersAsync(BearerToken, CancellationToken.None);
    }

    private static ServiceProvider Services(StubTraining training)
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal) { [TrainingClient.BaseUrlConfigurationKey] = "https://training.test" })
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton(configuration);
        services.AddTrainingClient(ShortDelays);
        services.ConfigureHttpClientDefaults(client => client.ConfigurePrimaryHttpMessageHandler(() => training));
        return services.BuildServiceProvider();
    }

    // The standard handler's rules with milliseconds instead of seconds
    private static void ShortDelays(HttpStandardResilienceOptions options)
    {
        options.Retry.Delay = TimeSpan.Zero;
        options.AttemptTimeout.Timeout = TimeSpan.FromMilliseconds(100);
        options.TotalRequestTimeout.Timeout = TimeSpan.FromMilliseconds(500);
        options.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(1);
    }

    /// <summary>Training's list of a trainer's PT-forløb: always the same status.</summary>
    private sealed class StubTraining(HttpStatusCode status) : HttpMessageHandler
    {
        public string? Path { get; private set; }

        public string? Authorization { get; private set; }

        public bool CannotBeReached { get; init; }

        public string Body { get; init; } = $$"""
            [
              { "memberId": "{{Anna}}", "trainerId": "5b1e2c3d-4f5a-4b6c-8d7e-9f0a1b2c3d4e", "startedAt": "2026-11-01T09:00:00+00:00", "sessions": [], "active": true },
              { "memberId": "{{Carl}}", "trainerId": "5b1e2c3d-4f5a-4b6c-8d7e-9f0a1b2c3d4e", "startedAt": "2026-06-01T09:00:00+00:00", "sessions": [], "active": false }
            ]
            """;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Path = request.RequestUri?.AbsolutePath;
            Authorization = request.Headers.Authorization?.ToString();
            if (CannotBeReached)
            {
                throw new HttpRequestException("No connection could be made to Training.");
            }

            Served.Enqueue(new FakeAnswer(request.Method, request.RequestUri?.AbsolutePath ?? string.Empty, status));
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(Body, Encoding.UTF8, "application/json") });
        }
    }
}
