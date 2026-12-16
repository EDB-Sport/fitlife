using System.Net;
using MemberPortal.Web.Clients.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace MemberPortal.Web.IntegrationTests;

/// <summary>
/// <c>/glemt-adgangskode</c> and <c>/nulstil-adgangskode</c> (#1098) open without a log-in, and each form posts through the real
/// pipeline, with the antiforgery token.
/// </summary>
[TestFixture]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class PasswordResetPagesTests : IDisposable
{
    private const string Token = "made-up-token_1-2";
    private const string ResetPage = "/nulstil-adgangskode?token=" + Token;

    private readonly PortalFactory _factory = new();
    private readonly HttpClient _client;

    public PasswordResetPagesTests()
    {
        // HTTPS, because the antiforgery cookie is Secure; no auto-redirect, so the tests see the redirects
        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [TestCase("/glemt-adgangskode")]
    [TestCase(ResetPage)]
    public async Task Page_WithoutLogIn_Opens(string page)
    {
        // Act
        using HttpResponseMessage response = await _client.GetAsync(new Uri(page, UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task ForgotPassword_PostsTheFormAndSaysAMailIsOnItsWay()
    {
        // Arrange
        string page = await _client.GetStringAsync(new Uri("/glemt-adgangskode", UriKind.Relative)).ConfigureAwait(false);
        Dictionary<string, string> fields = PortalForms.HiddenFields(page);
        fields[PortalForms.FieldName(page, "glemt-adgangskode", "email")] = "medlem@fitlife.test";

        // Act
        using var form = new FormUrlEncodedContent(fields);
        using HttpResponseMessage response = await _client.PostAsync(new Uri("/glemt-adgangskode", UriKind.Relative), form).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(_factory.Resets.LinkRequests, Is.EqualTo(new[] { new PasswordResetLinkRequest("medlem@fitlife.test") }));
        string answer = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.That(answer, Does.Contain("Hvis der findes en konto med den e-mail, har vi sendt et link til den."));
    }

    [Test]
    public async Task ResetPassword_PostsTheFormAndSendsThePersonToLogIndWithTheConfirmation()
    {
        // Arrange
        string page = await _client.GetStringAsync(new Uri(ResetPage, UriKind.Relative)).ConfigureAwait(false);
        Dictionary<string, string> fields = PortalForms.HiddenFields(page);
        fields[PortalForms.FieldName(page, "nulstil-adgangskode", "token")] = Token;
        fields[PortalForms.FieldName(page, "nulstil-adgangskode", "new-password")] = "made-up-password-2";
        fields[PortalForms.FieldName(page, "nulstil-adgangskode", "repeat-password")] = "made-up-password-2";

        // Act
        using var form = new FormUrlEncodedContent(fields);
        using HttpResponseMessage response = await _client.PostAsync(new Uri(ResetPage, UriKind.Relative), form).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(_factory.Resets.ResetRequests, Is.EqualTo(new[] { new ResetPasswordRequest(Token, "made-up-password-2") }));
        Uri location = response.Headers.Location ?? throw new AssertionException("The redirect has no Location.");
        Assert.That(location.IsAbsoluteUri ? location.PathAndQuery : location.OriginalString, Is.EqualTo("/log-ind?nulstillet=true"));
        string logIn = WebUtility.HtmlDecode(await _client.GetStringAsync(location).ConfigureAwait(false));
        Assert.That(logIn, Does.Contain("Din adgangskode er nulstillet. Log ind med den nye."));
    }

    private sealed class FakeResets : IPasswordResetClient
    {
        public List<PasswordResetLinkRequest> LinkRequests { get; } = [];

        public List<ResetPasswordRequest> ResetRequests { get; } = [];

        public Task RequestLinkAsync(PasswordResetLinkRequest request, CancellationToken cancellationToken)
        {
            LinkRequests.Add(request);
            return Task.CompletedTask;
        }

        public Task<ResetPasswordAnswer> ResetAsync(ResetPasswordRequest request, CancellationToken cancellationToken)
        {
            ResetRequests.Add(request);
            return Task.FromResult(ResetPasswordAnswer.PasswordReset);
        }
    }

    private sealed class PortalFactory : WebApplicationFactory<Program>
    {
        public FakeResets Resets { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureTestServices(services => services.AddSingleton<IPasswordResetClient>(Resets));
        }
    }
}
