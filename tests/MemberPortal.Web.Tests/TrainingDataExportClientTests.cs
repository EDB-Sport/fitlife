using System.Net;
using System.Text;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Identity;
using MemberPortal.Web.Clients.Training;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>The portal's call that fetches the logged-in member's export of their træningsdata and helbredsdata from Training (#1114).</summary>
public sealed class TrainingDataExportClientTests
{
    private const string ExportJson = """{"memberId":"5b1e2c3d-4f5a-4b6c-9d7e-8f9a0b1c2d3e","trainingPrograms":[]}""";

    [Test]
    public async Task GetMyTrainingDataExportAsync_On200_IsTrainingsFileUnchanged()
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.OK, ExportJson);
        await using ServiceProvider services = Services(gateway);

        // Act
        byte[] file = await services.GetRequiredService<ITrainingClient>().GetMyTrainingDataExportAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(Encoding.UTF8.GetString(file), Is.EqualTo(ExportJson));
            Assert.That(
                (gateway.Methods.Single(), gateway.Uris.Single()),
                Is.EqualTo((HttpMethod.Get, new Uri("https://gateway.test/api/training/training-programs/mine/export"))));
        });
    }

    [TestCase(HttpStatusCode.ServiceUnavailable)]
    [TestCase(HttpStatusCode.NotFound)]
    [TestCase(HttpStatusCode.Forbidden)]
    public async Task GetMyTrainingDataExportAsync_OnAnotherStatus_ThrowsTrainingUnavailable(HttpStatusCode status)
    {
        // Arrange
        using var gateway = new RecordingGateway(status, """{"code":"MembershipUnavailable"}""");
        await using ServiceProvider services = Services(gateway);
        ITrainingClient training = services.GetRequiredService<ITrainingClient>();

        // Act & Assert
        await Assert.ThatAsync(() => training.GetMyTrainingDataExportAsync(CancellationToken.None), Throws.TypeOf<TrainingUnavailableException>()).ConfigureAwait(false);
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
