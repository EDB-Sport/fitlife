using System.Net;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Identity;
using MemberPortal.Web.Clients.Training;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>The portal's calls for a Træner's calendar in Training (#1110): the list, add and remove, and the refusals with a code.</summary>
public sealed class TrainingClientTests
{
    private static readonly Guid TimeId = new("0b6f5f7e-2f0c-4b8e-9a51-6d2f4c1e7a90");
    private static readonly Guid Aarhus = new("11111111-1111-4111-8111-111111111111");
    private static readonly DateTimeOffset Start = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);

    private static readonly string Mine = $$"""
        [{"id":"{{TimeId}}","startTime":"2026-12-10T09:00:00+00:00","durationMinutes":45,"centerId":"{{Aarhus}}","isPicked":true}]
        """;

    [Test]
    public async Task GetMyAvailableTimesAsync_ReadsTheTimes()
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.OK, Mine);
        await using ServiceProvider services = Services(gateway);

        // Act
        IReadOnlyList<AvailableTimeResponse> answer = await services.GetRequiredService<ITrainingClient>().GetMyAvailableTimesAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(gateway.Uris, Is.EqualTo(new[] { new Uri("https://gateway.test/api/training/available-times/mine") }));
            Assert.That(answer, Is.EqualTo(new[] { new AvailableTimeResponse(TimeId, Start, 45, Aarhus, IsPicked: true) }));
        });
    }

    [TestCase(HttpStatusCode.Forbidden, "{}")]
    [TestCase(HttpStatusCode.InternalServerError, "{}")]
    [TestCase(HttpStatusCode.OK, "not json")]
    [TestCase(HttpStatusCode.OK, "null")]
    public async Task GetMyAvailableTimesAsync_OnAnythingElse_ThrowsTrainingUnavailable(HttpStatusCode status, string body)
    {
        // Arrange
        using var gateway = new RecordingGateway(status, body);
        await using ServiceProvider services = Services(gateway);
        ITrainingClient training = services.GetRequiredService<ITrainingClient>();

        // Act & Assert
        await Assert.ThatAsync(() => training.GetMyAvailableTimesAsync(CancellationToken.None), Throws.TypeOf<TrainingUnavailableException>()).ConfigureAwait(false);
    }

    [Test]
    public async Task AddAvailableTimeAsync_On201_PostsTheTimeAndIsOk()
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.Created, "{}");
        await using ServiceProvider services = Services(gateway);

        // Act
        ClientResult<int?> answer = await services.GetRequiredService<ITrainingClient>()
            .AddAvailableTimeAsync(new AddAvailableTimeRequest(Start, 45, Aarhus), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(answer.IsOk, Is.True);
            Assert.That((gateway.Methods.Single(), gateway.Uris.Single()), Is.EqualTo((HttpMethod.Post, new Uri("https://gateway.test/api/training/available-times"))));
            Assert.That(gateway.Body, Does.Contain("\"startTime\":\"2026-12-10T09:00:00+00:00\"").And.Contain("\"durationMinutes\":45").And.Contain($"\"centerId\":\"{Aarhus}\""));
        });
    }

    [TestCase(HttpStatusCode.BadRequest, "StartNotInTheFuture")]
    [TestCase(HttpStatusCode.Conflict, "OverlapsAnotherTime")]
    [TestCase(HttpStatusCode.Conflict, "ConcurrentChange")]
    public async Task AddAvailableTimeAsync_OnARefusal_GivesTheCode(HttpStatusCode status, string code)
    {
        // Arrange
        using var gateway = new RecordingGateway(status, $$"""{"code":"{{code}}"}""");
        await using ServiceProvider services = Services(gateway);

        // Act
        ClientResult<int?> answer = await services.GetRequiredService<ITrainingClient>()
            .AddAvailableTimeAsync(new AddAvailableTimeRequest(Start, 45, Aarhus), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That((answer.IsOk, answer.Status, answer.Code), Is.EqualTo((false, status, code)));
    }

    [Test]
    public async Task AddAvailableTimeAsync_On403WithoutACode_ThrowsTrainingUnavailable()
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.Forbidden, "{}");
        await using ServiceProvider services = Services(gateway);
        ITrainingClient training = services.GetRequiredService<ITrainingClient>();

        // Act & Assert
        await Assert.ThatAsync(() => training.AddAvailableTimeAsync(new AddAvailableTimeRequest(Start, 45, Aarhus), CancellationToken.None), Throws.TypeOf<TrainingUnavailableException>()).ConfigureAwait(false);
    }

    [Test]
    public async Task RemoveAvailableTimeAsync_On204_DeletesThatTimeAndIsOk()
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.NoContent, string.Empty);
        await using ServiceProvider services = Services(gateway);

        // Act
        ClientResult<int?> answer = await services.GetRequiredService<ITrainingClient>().RemoveAvailableTimeAsync(TimeId, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(answer.IsOk, Is.True);
            Assert.That((gateway.Methods.Single(), gateway.Uris.Single()), Is.EqualTo((HttpMethod.Delete, new Uri($"https://gateway.test/api/training/available-times/{TimeId}"))));
        });
    }

    [TestCase(HttpStatusCode.NotFound, "TimeNotFound")]
    [TestCase(HttpStatusCode.Conflict, "TimePicked")]
    public async Task RemoveAvailableTimeAsync_OnARefusal_GivesTheCode(HttpStatusCode status, string code)
    {
        // Arrange
        using var gateway = new RecordingGateway(status, $$"""{"code":"{{code}}"}""");
        await using ServiceProvider services = Services(gateway);

        // Act
        ClientResult<int?> answer = await services.GetRequiredService<ITrainingClient>().RemoveAvailableTimeAsync(TimeId, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That((answer.IsOk, answer.Status, answer.Code), Is.EqualTo((false, status, code)));
    }

    [Test]
    public async Task RemoveAvailableTimeAsync_On500_ThrowsTrainingUnavailable()
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.InternalServerError, "{}");
        await using ServiceProvider services = Services(gateway);
        ITrainingClient training = services.GetRequiredService<ITrainingClient>();

        // Act & Assert
        await Assert.ThatAsync(() => training.RemoveAvailableTimeAsync(TimeId, CancellationToken.None), Throws.TypeOf<TrainingUnavailableException>()).ConfigureAwait(false);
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
