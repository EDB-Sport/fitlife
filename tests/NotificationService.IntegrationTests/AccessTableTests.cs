using FitLife.Contracts.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace NotificationService.IntegrationTests;

/// <summary>
/// The NotificationService rows in docs/domain/ACCESS.md match the service's real endpoints (#489), and its OpenAPI document
/// lists the refusals they give (#784).
/// </summary>
public sealed class AccessTableTests
{
    [Test]
    public async Task AccessRows_MatchTheEndpoints()
    {
        // Arrange
        using var factory = new NotificationServiceFactory();

        // Act
        IReadOnlyList<string> differences = await AccessTable.CompareAsync("NotificationService", factory.Services).ConfigureAwait(false);

        // Assert
        Assert.That(differences, Is.Empty);
    }

    [Test]
    public async Task OpenApiDocument_OfAnOperationThatNeedsAToken_ListsItsRefusals()
    {
        // Arrange
        using var app = new NotificationServiceFactory();
        using WebApplicationFactory<Program> factory = app.WithWebHostBuilder(host => host.UseEnvironment("Development"));
        using HttpClient client = factory.CreateClient();

        // Act
        IReadOnlyList<string> missing = await AccessTable.UndocumentedRefusalsAsync("NotificationService", client).ConfigureAwait(false);

        // Assert
        Assert.That(missing, Is.Empty, string.Join('\n', missing));
    }
}
