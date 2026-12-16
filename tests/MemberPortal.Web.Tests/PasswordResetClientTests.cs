using System.Net;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// The portal's Glemt adgangskode calls to Identity from #1097 (#1098): <c>POST api/identity/password-reset</c> asks for a
/// Nulstillingslink, and <c>POST api/identity/password-reset/confirm</c> sets a new password with its token.
/// </summary>
public sealed class PasswordResetClientTests
{
    private static readonly PasswordResetLinkRequest LinkRequest = new("medlem@fitlife.test");
    private static readonly ResetPasswordRequest ResetRequest = new("made-up-token", "made-up-password-2");

    [Test]
    public async Task RequestLinkAsync_PostsTheEmailToTheGateway()
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.Accepted, string.Empty);
        await using ServiceProvider services = Services(gateway);

        // Act
        await Client(services).RequestLinkAsync(LinkRequest, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(gateway.Methods, Is.EqualTo(new[] { HttpMethod.Post }));
            Assert.That(gateway.Uris, Is.EqualTo(new[] { new Uri("https://gateway.test/api/identity/password-reset") }));
            Assert.That(gateway.Body, Is.EqualTo("""{"email":"medlem@fitlife.test"}"""));
        });
    }

    [TestCase(HttpStatusCode.BadRequest, """{"status":400}""")]
    [TestCase(HttpStatusCode.TooManyRequests, "")]
    [TestCase(HttpStatusCode.InternalServerError, "{}")]
    public async Task RequestLinkAsync_OnAnythingBut202_ThrowsIdentityUnavailable(HttpStatusCode status, string body)
    {
        // Arrange
        using var gateway = new RecordingGateway(status, body);
        await using ServiceProvider services = Services(gateway);
        IPasswordResetClient client = Client(services);

        // Act & Assert
        await Assert.ThatAsync(() => client.RequestLinkAsync(LinkRequest, CancellationToken.None), Throws.TypeOf<IdentityUnavailableException>()).ConfigureAwait(false);
    }

    [Test]
    public async Task ResetAsync_PostsTheTokenAndTheNewPasswordToTheGateway()
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.NoContent, string.Empty);
        await using ServiceProvider services = Services(gateway);

        // Act
        ResetPasswordAnswer answer = await Client(services).ResetAsync(ResetRequest, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(gateway.Methods, Is.EqualTo(new[] { HttpMethod.Post }));
            Assert.That(gateway.Uris, Is.EqualTo(new[] { new Uri("https://gateway.test/api/identity/password-reset/confirm") }));
            Assert.That(gateway.Body, Is.EqualTo("""{"token":"made-up-token","newPassword":"made-up-password-2"}"""));
            Assert.That(answer, Is.EqualTo(ResetPasswordAnswer.PasswordReset));
        });
    }

    [TestCase("UnknownLink", ResetPasswordAnswer.UnknownLink)]
    [TestCase("LinkAlreadyUsed", ResetPasswordAnswer.LinkAlreadyUsed)]
    [TestCase("LinkExpired", ResetPasswordAnswer.LinkExpired)]
    [TestCase("PasswordTooShort", ResetPasswordAnswer.PasswordTooShort)]
    public async Task ResetAsync_On400WithACode_SaysWhichCode(string code, ResetPasswordAnswer expected)
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.BadRequest, $$"""{"status":400,"code":"{{code}}"}""");
        await using ServiceProvider services = Services(gateway);

        // Act
        ResetPasswordAnswer answer = await Client(services).ResetAsync(ResetRequest, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(answer, Is.EqualTo(expected));
    }

    [TestCase(HttpStatusCode.BadRequest, """{"status":400}""")]
    [TestCase(HttpStatusCode.BadRequest, """{"status":400,"code":"SomethingElse"}""")]
    [TestCase(HttpStatusCode.TooManyRequests, "")]
    [TestCase(HttpStatusCode.InternalServerError, "{}")]
    public async Task ResetAsync_OnAnythingElse_ThrowsIdentityUnavailable(HttpStatusCode status, string body)
    {
        // Arrange
        using var gateway = new RecordingGateway(status, body);
        await using ServiceProvider services = Services(gateway);
        IPasswordResetClient client = Client(services);

        // Act & Assert
        await Assert.ThatAsync(() => client.ResetAsync(ResetRequest, CancellationToken.None), Throws.TypeOf<IdentityUnavailableException>()).ConfigureAwait(false);
    }

    [Test]
    public void Requests_ToString_HaveNeitherTheAddressTheTokenNorThePassword()
    {
        // Act
        string texts = $"{LinkRequest} {ResetRequest}";

        // Assert
        Assert.That(texts, Is.EqualTo("PasswordResetLinkRequest { } ResetPasswordRequest { }"));
    }

    private static IPasswordResetClient Client(ServiceProvider services)
    {
        return services.GetRequiredService<IPasswordResetClient>();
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
