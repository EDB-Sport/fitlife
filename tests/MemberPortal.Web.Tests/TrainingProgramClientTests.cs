using System.Net;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Identity;
using MemberPortal.Web.Clients.Training;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>The portal's calls for PT-forløb in Training (#1331): the trainer's and the member's lists, start one, add a træningspas.</summary>
public sealed class TrainingProgramClientTests
{
    private static readonly Guid MemberId = new("5b1e2c3d-4f5a-4b6c-9d7e-8f9a0b1c2d3e");
    private static readonly Guid TrainerId = new("9c8b7a6d-5e4f-4a3b-8c2d-1e0f9a8b7c6d");
    private static readonly Guid SessionId = new("0b6f5f7e-2f0c-4b8e-9a51-6d2f4c1e7a90");
    private static readonly DateTimeOffset Start = new(2026, 12, 10, 17, 0, 0, TimeSpan.Zero);

    private static readonly string Programs = $$"""
        [{"memberId":"{{MemberId}}","trainerId":"{{TrainerId}}","startedAt":"2026-12-05T10:00:00+00:00","sessions":[{"id":"{{SessionId}}","start":"2026-12-10T17:00:00+00:00"}],"active":true}]
        """;

    [TestCase("training-programs")]
    [TestCase("training-programs/mine")]
    public async Task GetTrainingProgramsAsync_ReadsTheProgramsWithTheirSessions(string path)
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.OK, Programs);
        await using ServiceProvider services = Services(gateway);
        ITrainingClient training = services.GetRequiredService<ITrainingClient>();

        // Act
        IReadOnlyList<TrainingProgramResponse> answer;
        if (path.EndsWith("mine", StringComparison.Ordinal))
        {
            answer = await training.GetMyTrainingProgramsAsync(CancellationToken.None).ConfigureAwait(false);
        }
        else
        {
            answer = await training.GetTrainersTrainingProgramsAsync(CancellationToken.None).ConfigureAwait(false);
        }

        // Assert
        TrainingProgramResponse program = answer.Single();
        Assert.Multiple(() =>
        {
            Assert.That(gateway.Uris, Is.EqualTo(new[] { new Uri($"https://gateway.test/api/training/{path}") }));
            Assert.That((program.MemberId, program.TrainerId), Is.EqualTo((MemberId, TrainerId)));
            Assert.That(program.Sessions, Is.EqualTo(new[] { new TrainingSessionResponse(SessionId, Start) }));
            Assert.That(program.Active, Is.True);
        });
    }

    [TestCase(HttpStatusCode.ServiceUnavailable, "{}")]
    [TestCase(HttpStatusCode.OK, "not json")]
    [TestCase(HttpStatusCode.OK, "null")]
    public async Task GetMyTrainingProgramsAsync_OnAnythingElse_ThrowsTrainingUnavailable(HttpStatusCode status, string body)
    {
        // Arrange
        using var gateway = new RecordingGateway(status, body);
        await using ServiceProvider services = Services(gateway);
        ITrainingClient training = services.GetRequiredService<ITrainingClient>();

        // Act & Assert
        await Assert.ThatAsync(() => training.GetMyTrainingProgramsAsync(CancellationToken.None), Throws.TypeOf<TrainingUnavailableException>()).ConfigureAwait(false);
    }

    [Test]
    public async Task StartTrainingProgramAsync_On201_PostsTheMemberAndIsOk()
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.Created, "{}");
        await using ServiceProvider services = Services(gateway);

        // Act
        ClientResult<int?> answer = await services.GetRequiredService<ITrainingClient>().StartTrainingProgramAsync(MemberId, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(answer.IsOk, Is.True);
            Assert.That((gateway.Methods.Single(), gateway.Uris.Single()), Is.EqualTo((HttpMethod.Post, new Uri("https://gateway.test/api/training/training-programs"))));
            Assert.That(gateway.Body, Does.Contain($"\"memberId\":\"{MemberId}\""));
        });
    }

    [Test]
    public async Task StartTrainingProgramAsync_On409_IsAProblemWithTheCode()
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.Conflict, """{"code":"ProgramAlreadyStarted"}""");
        await using ServiceProvider services = Services(gateway);

        // Act
        ClientResult<int?> answer = await services.GetRequiredService<ITrainingClient>().StartTrainingProgramAsync(MemberId, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That((answer.IsOk, answer.Code), Is.EqualTo((false, "ProgramAlreadyStarted")));
    }

    [Test]
    public async Task AddTrainingSessionAsync_On201_PostsTheStartToTheMembersProgram()
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.Created, "{}");
        await using ServiceProvider services = Services(gateway);

        // Act
        ClientResult<int?> answer = await services.GetRequiredService<ITrainingClient>().AddTrainingSessionAsync(MemberId, Start, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(answer.IsOk, Is.True);
            Assert.That((gateway.Methods.Single(), gateway.Uris.Single()), Is.EqualTo((HttpMethod.Post, new Uri($"https://gateway.test/api/training/training-programs/{MemberId}/sessions"))));
            Assert.That(gateway.Body, Does.Contain("\"start\":\"2026-12-10T17:00:00+00:00\""));
        });
    }

    [Test]
    public async Task AddTrainingSessionAsync_On500_ThrowsTrainingUnavailable()
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.InternalServerError, "{}");
        await using ServiceProvider services = Services(gateway);
        ITrainingClient training = services.GetRequiredService<ITrainingClient>();

        // Act & Assert
        await Assert.ThatAsync(() => training.AddTrainingSessionAsync(MemberId, Start, CancellationToken.None), Throws.TypeOf<TrainingUnavailableException>()).ConfigureAwait(false);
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
