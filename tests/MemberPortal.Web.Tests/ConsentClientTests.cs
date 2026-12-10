using System.Net;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Identity;
using MemberPortal.Web.Clients.Training;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// The portal's calls for a member's Samtykke and log of helbredsdata reads in Training (#1327): the member's consents,
/// give and withdraw one trainer's, and the log of reads.
/// </summary>
public sealed class ConsentClientTests
{
    private static readonly Guid TrainerId = new("9c8b7a6d-5e4f-4a3b-8c2d-1e0f9a8b7c6d");
    private static readonly DateTimeOffset GivenAt = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ReadAt = new(2026, 12, 3, 8, 0, 0, TimeSpan.Zero);

    private static readonly string Given = $$"""
        [{"trainerId":"{{TrainerId}}","givenAt":"2026-12-01T09:00:00+00:00"}]
        """;

    private static readonly string Reads = $$"""
        [{"readBy":"{{TrainerId}}","readAt":"2026-12-03T08:00:00+00:00"}]
        """;

    [Test]
    public async Task GetMyConsentsAsync_ReadsTheConsentsTheMemberHasGiven()
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.OK, Given);
        await using ServiceProvider services = Services(gateway);

        // Act
        IReadOnlyList<ConsentResponse> answer = await services.GetRequiredService<ITrainingClient>().GetMyConsentsAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(gateway.Uris, Is.EqualTo(new[] { new Uri("https://gateway.test/api/training/consents/mine") }));
            Assert.That(answer, Is.EqualTo(new[] { new ConsentResponse(TrainerId, GivenAt) }));
        });
    }

    [TestCase(HttpStatusCode.ServiceUnavailable, "{}")]
    [TestCase(HttpStatusCode.OK, "not json")]
    [TestCase(HttpStatusCode.OK, "null")]
    public async Task GetMyConsentsAsync_OnAnythingElse_ThrowsTrainingUnavailable(HttpStatusCode status, string body)
    {
        // Arrange
        using var gateway = new RecordingGateway(status, body);
        await using ServiceProvider services = Services(gateway);
        ITrainingClient training = services.GetRequiredService<ITrainingClient>();

        // Act & Assert
        await Assert.ThatAsync(() => training.GetMyConsentsAsync(CancellationToken.None), Throws.TypeOf<TrainingUnavailableException>()).ConfigureAwait(false);
    }

    [Test]
    public async Task GiveConsentAsync_On204_PutsTheTrainerAndIsOk()
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.NoContent, string.Empty);
        await using ServiceProvider services = Services(gateway);

        // Act
        ClientResult<int?> answer = await services.GetRequiredService<ITrainingClient>().GiveConsentAsync(TrainerId, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(answer.IsOk, Is.True);
            Assert.That((gateway.Methods.Single(), gateway.Uris.Single()), Is.EqualTo((HttpMethod.Put, new Uri($"https://gateway.test/api/training/consents/mine/{TrainerId}"))));
        });
    }

    [TestCase(HttpStatusCode.NotFound, "NotAMember")]
    [TestCase(HttpStatusCode.Conflict, "ConcurrentChange")]
    [TestCase(HttpStatusCode.ServiceUnavailable, "MembershipUnavailable")]
    public async Task GiveConsentAsync_OnARefusal_GivesTheCode(HttpStatusCode status, string code)
    {
        // Arrange
        using var gateway = new RecordingGateway(status, $$"""{"code":"{{code}}"}""");
        await using ServiceProvider services = Services(gateway);

        // Act
        ClientResult<int?> answer = await services.GetRequiredService<ITrainingClient>().GiveConsentAsync(TrainerId, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That((answer.IsOk, answer.Status, answer.Code), Is.EqualTo((false, status, code)));
    }

    [Test]
    public async Task GiveConsentAsync_On500_ThrowsTrainingUnavailable()
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.InternalServerError, "{}");
        await using ServiceProvider services = Services(gateway);
        ITrainingClient training = services.GetRequiredService<ITrainingClient>();

        // Act & Assert
        await Assert.ThatAsync(() => training.GiveConsentAsync(TrainerId, CancellationToken.None), Throws.TypeOf<TrainingUnavailableException>()).ConfigureAwait(false);
    }

    [Test]
    public async Task GiveConsentAsync_On503WithoutACode_ThrowsTrainingUnavailable()
    {
        // Arrange: a 503 with a code is MembershipUnavailable; without one, Training itself is down
        using var gateway = new RecordingGateway(HttpStatusCode.ServiceUnavailable, "{}");
        await using ServiceProvider services = Services(gateway);
        ITrainingClient training = services.GetRequiredService<ITrainingClient>();

        // Act & Assert
        await Assert.ThatAsync(() => training.GiveConsentAsync(TrainerId, CancellationToken.None), Throws.TypeOf<TrainingUnavailableException>()).ConfigureAwait(false);
    }

    [Test]
    public async Task WithdrawConsentAsync_On204_DeletesTheTrainerAndIsOk()
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.NoContent, string.Empty);
        await using ServiceProvider services = Services(gateway);

        // Act
        ClientResult<int?> answer = await services.GetRequiredService<ITrainingClient>().WithdrawConsentAsync(TrainerId, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(answer.IsOk, Is.True);
            Assert.That((gateway.Methods.Single(), gateway.Uris.Single()), Is.EqualTo((HttpMethod.Delete, new Uri($"https://gateway.test/api/training/consents/mine/{TrainerId}"))));
        });
    }

    [TestCase(HttpStatusCode.NotFound, "ConsentNotGiven")]
    [TestCase(HttpStatusCode.NotFound, "NotAMember")]
    [TestCase(HttpStatusCode.Conflict, "ConcurrentChange")]
    public async Task WithdrawConsentAsync_OnARefusal_GivesTheCode(HttpStatusCode status, string code)
    {
        // Arrange
        using var gateway = new RecordingGateway(status, $$"""{"code":"{{code}}"}""");
        await using ServiceProvider services = Services(gateway);

        // Act
        ClientResult<int?> answer = await services.GetRequiredService<ITrainingClient>().WithdrawConsentAsync(TrainerId, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That((answer.IsOk, answer.Status, answer.Code), Is.EqualTo((false, status, code)));
    }

    [Test]
    public async Task WithdrawConsentAsync_On500_ThrowsTrainingUnavailable()
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.InternalServerError, "{}");
        await using ServiceProvider services = Services(gateway);
        ITrainingClient training = services.GetRequiredService<ITrainingClient>();

        // Act & Assert
        await Assert.ThatAsync(() => training.WithdrawConsentAsync(TrainerId, CancellationToken.None), Throws.TypeOf<TrainingUnavailableException>()).ConfigureAwait(false);
    }

    [Test]
    public async Task GetMyHealthDataReadsAsync_ReadsTheLogOfReads()
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.OK, Reads);
        await using ServiceProvider services = Services(gateway);

        // Act
        IReadOnlyList<HealthDataReadResponse> answer = await services.GetRequiredService<ITrainingClient>().GetMyHealthDataReadsAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(gateway.Uris, Is.EqualTo(new[] { new Uri("https://gateway.test/api/training/health-data-reads/mine") }));
            Assert.That(answer, Is.EqualTo(new[] { new HealthDataReadResponse(TrainerId, ReadAt) }));
        });
    }

    [TestCase(HttpStatusCode.ServiceUnavailable, "{}")]
    [TestCase(HttpStatusCode.OK, "not json")]
    [TestCase(HttpStatusCode.OK, "null")]
    public async Task GetMyHealthDataReadsAsync_OnAnythingElse_ThrowsTrainingUnavailable(HttpStatusCode status, string body)
    {
        // Arrange
        using var gateway = new RecordingGateway(status, body);
        await using ServiceProvider services = Services(gateway);
        ITrainingClient training = services.GetRequiredService<ITrainingClient>();

        // Act & Assert
        await Assert.ThatAsync(() => training.GetMyHealthDataReadsAsync(CancellationToken.None), Throws.TypeOf<TrainingUnavailableException>()).ConfigureAwait(false);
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
