using System.Net;
using System.Text;
using System.Text.Json;
using MemberPortal.Web.Clients.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace MemberPortal.Web.IntegrationTests;

/// <summary>
/// <c>/admin/konti</c> (#741) is for Admin only, through the real pipeline: the roles come from the token into the
/// cookie at log-in, and <c>FitLifePolicies.Admin</c> checks them. "Giv træner" posts with the antiforgery token.
/// </summary>
[TestFixture]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class AdminAccountsTests : IDisposable
{
    private static readonly Guid MedlemId = new("00000000-0000-0000-0000-00000000000b");

    private readonly PortalFactory _factory = new();
    private readonly HttpClient _client;

    public AdminAccountsTests()
    {
        // HTTPS, because the cookie is Secure; no auto-redirect, so the tests see the redirects
        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [Test]
    public async Task Accounts_WithoutLogIn_RedirectsToLogInd()
    {
        // Act
        using HttpResponseMessage response = await _client.GetAsync(new Uri("/admin/konti", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(PortalForms.RedirectPath(_client, response), Is.EqualTo("/log-ind"));
    }

    [TestCase("traener@fitlife.test")]
    [TestCase("medlem@fitlife.test")]
    public async Task Accounts_AsTraener_IsNotShown(string email)
    {
        // Arrange
        using HttpResponseMessage logIn = await LogInAsync(email).ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await _client.GetAsync(new Uri("/admin/konti", UriKind.Relative)).ConfigureAwait(false);

        // Assert: sent to the portal's own page (#896), and not one e-mail address of the list
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(PortalForms.RedirectPath(_client, response), Is.EqualTo(PortalRoutes.AccessDenied));
        Assert.That(await response.Content.ReadAsStringAsync().ConfigureAwait(false), Does.Not.Contain("medlem@fitlife.test"));
        Assert.That(_factory.Identity.GetAccountsCalls, Is.Zero);
    }

    [Test]
    public async Task Accounts_AsAdmin_ListsTheAccountsAndShowsTheNavLink()
    {
        // Arrange
        using HttpResponseMessage logIn = await LogInAsync("admin@fitlife.test").ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await _client.GetAsync(new Uri("/admin/konti", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        string page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.That(page, Does.Contain("medlem@fitlife.test").And.Contain("Giv træner").And.Contain("href=\"admin/konti\""));
    }

    [Test]
    public async Task GiveTraener_AsAdmin_PostsWithTheFormAndShowsTheConfirmation()
    {
        // Arrange
        using HttpResponseMessage logIn = await LogInAsync("admin@fitlife.test").ConfigureAwait(false);
        string page = await _client.GetStringAsync(new Uri("/admin/konti", UriKind.Relative)).ConfigureAwait(false);

        // Act: what the browser sends for the account's button, its form's hidden fields
        using var form = new FormUrlEncodedContent(PortalForms.HiddenFields(page));
        using HttpResponseMessage response = await _client.PostAsync(new Uri("/admin/konti", UriKind.Relative), form).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(_factory.Identity.GivenTraener, Is.EqualTo((Guid[])[MedlemId]));
        string answer = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.That(answer, Does.Contain("medlem@fitlife.test er nu træner."));
    }

    [Test]
    public async Task GiveTraener_PostedTwice_GivesAgainAndNeverTakes()
    {
        // Arrange: the same "Giv træner" form posted twice (a double click, the back button, a second tab or another Admin)
        using HttpResponseMessage logIn = await LogInAsync("admin@fitlife.test").ConfigureAwait(false);
        string page = await _client.GetStringAsync(new Uri("/admin/konti", UriKind.Relative)).ConfigureAwait(false);
        Dictionary<string, string> fields = PortalForms.HiddenFields(page);
        using var first = new FormUrlEncodedContent(fields);
        using HttpResponseMessage firstResponse = await _client.PostAsync(new Uri("/admin/konti", UriKind.Relative), first).ConfigureAwait(false);

        // Act: the account is Træner by now
        using var second = new FormUrlEncodedContent(fields);
        using HttpResponseMessage response = await _client.PostAsync(new Uri("/admin/konti", UriKind.Relative), second).ConfigureAwait(false);

        // Assert: the button does what its label says; Identity's PUT is idempotent, and the fake throws if the role is taken
        string answer = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(_factory.Identity.GivenTraener, Is.EqualTo((Guid[])[MedlemId, MedlemId]));
            Assert.That(answer, Does.Contain("medlem@fitlife.test er nu træner."));
        });
    }

    [Test]
    public async Task GiveTraener_WithoutTheAntiforgeryToken_IsRefused()
    {
        // Arrange
        using HttpResponseMessage logIn = await LogInAsync("admin@fitlife.test").ConfigureAwait(false);
        string page = await _client.GetStringAsync(new Uri("/admin/konti", UriKind.Relative)).ConfigureAwait(false);
        Dictionary<string, string> fields = PortalForms.HiddenFields(page);
        fields.Remove("__RequestVerificationToken");

        // Act
        using var form = new FormUrlEncodedContent(fields);
        using HttpResponseMessage response = await _client.PostAsync(new Uri("/admin/konti", UriKind.Relative), form).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(_factory.Identity.GivenTraener, Is.Empty);
    }

    private async Task<HttpResponseMessage> LogInAsync(string email)
    {
        string page = await _client.GetStringAsync(new Uri("/log-ind", UriKind.Relative)).ConfigureAwait(false);
        Dictionary<string, string> fields = PortalForms.HiddenFields(page);
        fields["Fields.Email"] = email;
        fields["Fields.Password"] = "hemmelig-adgangskode";
        using var form = new FormUrlEncodedContent(fields);
        return await _client.PostAsync(new Uri("/log-ind", UriKind.Relative), form).ConfigureAwait(false);
    }

    /// <summary>Identity: a token with the roles the e-mail address names, and one account without Træner.</summary>
    private sealed class FakeIdentity : IIdentityClient
    {
        public int GetAccountsCalls { get; private set; }

        public List<Guid> GivenTraener { get; } = [];

        public Task<CreateAccountAnswer> CreateAccountAsync(CreateAccountRequest request, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The Admin page creates no account.");
        }

        public Task<TokenResponse?> LogInAsync(LogInRequest request, CancellationToken cancellationToken)
        {
            string[] roles = request.Email switch
            {
                "admin@fitlife.test" => ["Admin"],
                "traener@fitlife.test" => ["Medlem", "Træner"],
                _ => ["Medlem"],
            };
            return Task.FromResult<TokenResponse?>(new TokenResponse(Token(roles), new DateTimeOffset(2030, 1, 1, 12, 0, 0, TimeSpan.Zero)));
        }

        public Task<IReadOnlyList<AccountResponse>> GetAccountsAsync(CancellationToken cancellationToken)
        {
            GetAccountsCalls++;
            string[] roles = ["Medlem"];
            if (GivenTraener.Count > 0)
            {
                roles = ["Medlem", "Træner"];
            }

            return Task.FromResult<IReadOnlyList<AccountResponse>>([new AccountResponse(MedlemId, "medlem@fitlife.test", roles)]);
        }

        public Task<TokenResponse?> GiveMyMedlemRoleAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("This test gives no role Medlem.");
        }

        public Task GiveTraenerAsync(Guid accountId, CancellationToken cancellationToken)
        {
            GivenTraener.Add(accountId);
            return Task.CompletedTask;
        }

        public Task<TakeTraenerAnswer> TakeTraenerAsync(Guid accountId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The test gives Træner only.");
        }

        // Shaped as Identity's token (ADR 009), not signed: the portal only reads it
        private static string Token(string[] roles)
        {
            object role = roles;
            if (roles.Length == 1)
            {
                role = roles[0];
            }

            string header = Encode(new Dictionary<string, object>(StringComparer.Ordinal) { ["alg"] = "HS256" });
            string payload = Encode(new Dictionary<string, object>(StringComparer.Ordinal) { ["sub"] = Guid.NewGuid(), ["role"] = role });
            return $"{header}.{payload}.c2lnbmF0dXJl";
        }

        private static string Encode(Dictionary<string, object> part)
        {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(part))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }
    }

    private sealed class PortalFactory : WebApplicationFactory<Program>
    {
        public FakeIdentity Identity { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureTestServices(services => services.AddSingleton<IIdentityClient>(Identity));
        }
    }
}
