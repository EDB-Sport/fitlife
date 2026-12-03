using System.Net.Http.Json;
using System.Text.Json;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using IdentityService.Mail;
using Microsoft.Extensions.Configuration;

namespace IdentityService.IntegrationTests.Mail;

/// <summary>
/// The SMTP sender mails a Nulstillingslink (#1097, ADR 012) to Mailpit, the local mail catcher compose runs, and the test reads
/// the mail back through Mailpit's API. The image is the one compose uses (deploy/compose/infrastructure.yml).
/// </summary>
public sealed class SmtpPasswordResetMailSenderTests
{
    private const string MailpitImage = "axllent/mailpit:v1.34.1@sha256:1c0beb8db617aa61841cfcbb166529a6c246f606059038e3b0bf08d609fbfb3d";
    private const string LinkPage = "http://localhost:8080/nulstil-adgangskode";
    private const string From = "FitLife <no-reply@fitlife.example>";

    private IContainer? _mailpit;
    private SocketsHttpHandler? _handler;
    private HttpClient? _api;

    [OneTimeSetUp]
    public async Task StartMailpitAsync()
    {
        _mailpit = new ContainerBuilder(MailpitImage)
            .WithPortBinding(1025, assignRandomHostPort: true)
            .WithPortBinding(8025, assignRandomHostPort: true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request => request.ForPort(8025).ForPath("/readyz")))
            .Build();
        await _mailpit.StartAsync().ConfigureAwait(false);
        _handler = new SocketsHttpHandler();
        _api = new HttpClient(_handler, disposeHandler: false) { BaseAddress = new Uri($"http://{_mailpit.Hostname}:{_mailpit.GetMappedPublicPort(8025)}") };
    }

    [OneTimeTearDown]
    public async Task StopMailpitAsync()
    {
        _api?.Dispose();
        _handler?.Dispose();
        if (_mailpit is not null)
        {
            await _mailpit.DisposeAsync().ConfigureAwait(false);
        }
    }

    [Test]
    public async Task SendAsync_MailsTheAddressALinkToThePortalPageWithTheToken()
    {
        // Arrange
        string email = $"anna-{Guid.NewGuid():N}@fitlife.example";
        var sender = new SmtpPasswordResetMailSender(Settings());

        // Act
        await sender.SendAsync(email, "the-token_1", CancellationToken.None).ConfigureAwait(false);

        // Assert
        JsonElement message = await OnlyMessageToAsync(email).ConfigureAwait(false);
        Assert.That(message.GetProperty("From").GetProperty("Address").GetString(), Is.EqualTo("no-reply@fitlife.example"));
        Assert.That(message.GetProperty("Subject").GetString(), Is.EqualTo("Nulstil din adgangskode"));
        string text = await TextAsync(message.GetProperty("ID").GetString() ?? string.Empty).ConfigureAwait(false);
        Assert.That(text, Does.Contain($"{LinkPage}?token=the-token_1"));
    }

    private IConfiguration Settings()
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["Smtp:Host"] = _mailpit?.Hostname,
                ["Smtp:Port"] = _mailpit?.GetMappedPublicPort(1025).ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["Smtp:Security"] = "None",
                ["Smtp:From"] = From,
                ["PasswordReset:LinkPage"] = LinkPage,
            })
            .Build();
    }

    private async Task<JsonElement> OnlyMessageToAsync(string email)
    {
        using JsonDocument messages = await Api.GetFromJsonAsync<JsonDocument>(new Uri($"/api/v1/search?query=to:{email}", UriKind.Relative)).ConfigureAwait(false)
            ?? throw new AssertionException("Mailpit answered no JSON.");
        JsonElement[] found = [.. messages.RootElement.GetProperty("messages").EnumerateArray()];
        Assert.That(found, Has.Length.EqualTo(1), $"mails to {email}");
        return found[0].Clone();
    }

    private async Task<string> TextAsync(string id)
    {
        using JsonDocument message = await Api.GetFromJsonAsync<JsonDocument>(new Uri($"/api/v1/message/{id}", UriKind.Relative)).ConfigureAwait(false)
            ?? throw new AssertionException("Mailpit answered no JSON.");
        return message.RootElement.GetProperty("Text").GetString() ?? string.Empty;
    }

    private HttpClient Api => _api ?? throw new InvalidOperationException("Mailpit hasn't started.");
}
