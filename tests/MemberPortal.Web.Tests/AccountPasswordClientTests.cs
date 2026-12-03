using System.Net;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>The portal changes the logged-in person's password with <c>PUT api/identity/accounts/me/password</c> (#1195).</summary>
public sealed class AccountPasswordClientTests
{
    private static readonly ChangePasswordRequest Request = new("made-up-password-1", "made-up-password-2");

    [Test]
    public async Task ChangeAsync_PutsBothPasswordsToTheGateway()
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.NoContent, string.Empty);
        await using ServiceProvider services = Services(gateway);

        // Act
        ChangePasswordAnswer answer = await Client(services).ChangeAsync(Request, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(gateway.Methods, Is.EqualTo(new[] { HttpMethod.Put }));
            Assert.That(gateway.Uris, Is.EqualTo(new[] { new Uri("https://gateway.test/api/identity/accounts/me/password") }));
            Assert.That(gateway.Body, Is.EqualTo("""{"currentPassword":"made-up-password-1","newPassword":"made-up-password-2"}"""));
            Assert.That(answer, Is.EqualTo(ChangePasswordAnswer.Changed));
        });
    }

    [Test]
    public async Task ChangeAsync_On409WrongPassword_SaysWrongPassword()
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.Conflict, """{"status":409,"code":"WrongPassword"}""");
        await using ServiceProvider services = Services(gateway);

        // Act
        ChangePasswordAnswer answer = await Client(services).ChangeAsync(Request, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(answer, Is.EqualTo(ChangePasswordAnswer.WrongPassword));
    }

    [Test]
    public async Task ChangeAsync_On400_SaysRejected()
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.BadRequest, """{"status":400}""");
        await using ServiceProvider services = Services(gateway);

        // Act
        ChangePasswordAnswer answer = await Client(services).ChangeAsync(Request, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(answer, Is.EqualTo(ChangePasswordAnswer.Rejected));
    }

    [TestCase(HttpStatusCode.Conflict, """{"status":409,"code":"SomethingElse"}""")]
    [TestCase(HttpStatusCode.Unauthorized, "")]
    [TestCase(HttpStatusCode.TooManyRequests, "")]
    [TestCase(HttpStatusCode.InternalServerError, "{}")]
    public async Task ChangeAsync_OnAnythingElse_ThrowsIdentityUnavailable(HttpStatusCode status, string body)
    {
        // Arrange
        using var gateway = new RecordingGateway(status, body);
        await using ServiceProvider services = Services(gateway);
        IAccountPasswordClient client = Client(services);

        // Act & Assert
        await Assert.ThatAsync(() => client.ChangeAsync(Request, CancellationToken.None), Throws.TypeOf<IdentityUnavailableException>()).ConfigureAwait(false);
    }

    [Test]
    public void ChangePasswordRequest_ToString_HasNeitherPassword()
    {
        // Act
        string text = Request.ToString();

        // Assert
        Assert.That(text, Is.EqualTo("ChangePasswordRequest { }"));
    }

    private static IAccountPasswordClient Client(ServiceProvider services)
    {
        return services.GetRequiredService<IAccountPasswordClient>();
    }

    private static ServiceProvider Services(RecordingGateway gateway)
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal) { [IdentityClient.BaseUrlConfigurationKey] = "https://gateway.test" })
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton(configuration);
        services.AddHttpContextAccessor();
        services.AddIdentityClient();
        services.ConfigureHttpClientDefaults(client => client.ConfigurePrimaryHttpMessageHandler(() => gateway));
        return services.BuildServiceProvider();
    }
}
