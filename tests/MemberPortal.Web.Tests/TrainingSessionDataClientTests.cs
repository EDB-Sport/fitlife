using System.Net;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Identity;
using MemberPortal.Web.Clients.Training;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>The portal's calls that write a træningspas's træningsdata and helbredsdata in Training (#1113).</summary>
public sealed class TrainingSessionDataClientTests
{
    private static readonly Guid MemberId = new("5b1e2c3d-4f5a-4b6c-9d7e-8f9a0b1c2d3e");
    private static readonly Guid SessionId = new("0b6f5f7e-2f0c-4b8e-9a51-6d2f4c1e7a90");

    private static readonly TrainingData Squats = new([new Exercise("Squat", 3, 8, 62.5m)], "Godt pas");

    [Test]
    public async Task RecordTrainingDataAsync_On204_PutsTheExercisesAndNotesOnTheTrainingSession()
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.NoContent, string.Empty);
        await using ServiceProvider services = Services(gateway);

        // Act
        ClientResult<int?> answer = await services.GetRequiredService<ITrainingClient>()
            .RecordTrainingDataAsync(MemberId, SessionId, Squats, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(answer.IsOk, Is.True);
            Assert.That(
                (gateway.Methods.Single(), gateway.Uris.Single()),
                Is.EqualTo((HttpMethod.Put, new Uri($"https://gateway.test/api/training/training-programs/{MemberId}/sessions/{SessionId}/training-data"))));
            Assert.That(gateway.Body, Does.Contain("\"name\":\"Squat\"").And.Contain("\"load\":62.5").And.Contain("\"notes\":\"Godt pas\""));
        });
    }

    [Test]
    public async Task RecordTrainingDataAsync_On400_IsAProblemWithTheCode()
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.BadRequest, """{"code":"TrainingDataInvalid"}""");
        await using ServiceProvider services = Services(gateway);

        // Act
        ClientResult<int?> answer = await services.GetRequiredService<ITrainingClient>()
            .RecordTrainingDataAsync(MemberId, SessionId, Squats, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That((answer.IsOk, answer.Code), Is.EqualTo((false, "TrainingDataInvalid")));
    }

    [Test]
    public async Task RecordHealthDataAsync_On204_PutsThePulseAndWeightOnTheTrainingSession()
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.NoContent, string.Empty);
        await using ServiceProvider services = Services(gateway);

        // Act
        ClientResult<int?> answer = await services.GetRequiredService<ITrainingClient>()
            .RecordHealthDataAsync(MemberId, SessionId, new HealthData(142, 81.5m), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(answer.IsOk, Is.True);
            Assert.That(
                (gateway.Methods.Single(), gateway.Uris.Single()),
                Is.EqualTo((HttpMethod.Put, new Uri($"https://gateway.test/api/training/training-programs/{MemberId}/sessions/{SessionId}/health-data"))));
            Assert.That(gateway.Body, Does.Contain("\"pulse\":142").And.Contain("\"weight\":81.5"));
        });
    }

    [Test]
    public async Task RecordHealthDataAsync_On403WithConsentNotGiven_IsAProblemWithTheCode()
    {
        // Arrange: without the member's Samtykke Training says no with 403 and a code
        using var gateway = new RecordingGateway(HttpStatusCode.Forbidden, """{"code":"ConsentNotGiven"}""");
        await using ServiceProvider services = Services(gateway);

        // Act
        ClientResult<int?> answer = await services.GetRequiredService<ITrainingClient>()
            .RecordHealthDataAsync(MemberId, SessionId, new HealthData(142, null), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That((answer.IsOk, answer.Code), Is.EqualTo((false, "ConsentNotGiven")));
    }

    [Test]
    public async Task RecordTrainingDataAsync_On403_ThrowsTrainingUnavailable()
    {
        // Arrange: only the helbredsdata call has a 403 with a code; elsewhere it is a token without the role
        using var gateway = new RecordingGateway(HttpStatusCode.Forbidden, "{}");
        await using ServiceProvider services = Services(gateway);
        ITrainingClient training = services.GetRequiredService<ITrainingClient>();

        // Act & Assert
        await Assert.ThatAsync(
                () => training.RecordTrainingDataAsync(MemberId, SessionId, Squats, CancellationToken.None),
                Throws.TypeOf<TrainingUnavailableException>())
            .ConfigureAwait(false);
    }

    private static ServiceProvider Services(RecordingGateway gateway)
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal) { [IdentityClient.BaseUrlConfigurationKey] = "https://gateway.test" })
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton(configuration);
        services.AddHttpContextAccessor();
        services.AddTrainingClient();
        services.ConfigureHttpClientDefaults(client => client.ConfigurePrimaryHttpMessageHandler(() => gateway));
        return services.BuildServiceProvider();
    }
}
