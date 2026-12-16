using System.Net;
using FitLife.Authentication;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Identity;
using MemberPortal.Web.Clients.Membership;
using MemberPortal.Web.Clients.Notification;
using MemberPortal.Web.Components.Pages.Staff;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using NUnit.Framework;

namespace MemberPortal.Web.IntegrationTests;

/// <summary>
/// <c>/personale/beskeder</c> is staff only (#740): through the real pipeline, a member's cookie never reaches the page,
/// because only the real pipeline reads the page's <c>[Authorize(Policy = TraenerOrAdmin)]</c>.
/// </summary>
[TestFixture]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // a new portal and cookie jar per test
public sealed class NotificationLogTests : IDisposable
{
    private const string Password = "hemmelig-adgangskode";
    private static readonly Guid AnnaAccount = new("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa");
    private static readonly Guid AnnaMember = new("11111111-1111-4111-8111-111111111111");

    private readonly PortalFactory _factory = new();
    private readonly HttpClient _client;

    public NotificationLogTests()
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
    public async Task NotificationLog_AsAMember_IsNotShown()
    {
        // Arrange: a member's cookie, with no staff role
        using HttpResponseMessage logIn = await LogInAsync(FitLifeRoles.Medlem).ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await _client.GetAsync(new Uri("/personale/beskeder", UriKind.Relative)).ConfigureAwait(false);

        // Assert: the pipeline sends a member to the portal's own page (#896), and Notification is never asked
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(PortalForms.RedirectPath(_client, response), Is.EqualTo(PortalRoutes.AccessDenied));
        Assert.That(_factory.Notifications.Calls, Is.Zero);
    }

    [Test]
    public async Task NotificationLog_AsTraener_PostsTheChosenMemberAndShowsTheLog()
    {
        // Arrange: a Træner's cookie, and the page with its list of members
        using HttpResponseMessage logIn = await LogInAsync(FitLifeRoles.Traener).ConfigureAwait(false);
        string page = await _client.GetStringAsync(new Uri("/personale/beskeder", UriKind.Relative)).ConfigureAwait(false);
        Dictionary<string, string> fields = PortalForms.HiddenFields(page);
        fields[PortalForms.FieldName(page, "vis-notifikationer", "account-id")] = AnnaAccount.ToString();

        // Act: post the field the browser sends for the chosen member (#894)
        using var form = new FormUrlEncodedContent(fields);
        using HttpResponseMessage response = await _client.PostAsync(new Uri("/personale/beskeder", UriKind.Relative), form).ConfigureAwait(false);

        // Assert: the list named the member by e-mail address, Membership mapped the account, Notification got the member id
        string answer = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.Multiple(() =>
        {
            Assert.That(page, Does.Contain($"value=\"{AnnaAccount}\">anna@fitlife.test</option>"));
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(_factory.Membership.AccountId, Is.EqualTo(AnnaAccount));
            Assert.That(_factory.Notifications.MemberId, Is.EqualTo(AnnaMember.ToString()));
            Assert.That(answer, Does.Contain(NotificationLog.NoEntriesSentence));
        });
    }

    [Test]
    public async Task NotificationLog_AsTraener_PostingEveryFieldOfTheFormAsABrowserDoes_ShowsTheLog()
    {
        // Arrange: a Træner's cookie, and every hidden field of the page's own form, duplicates kept, as a browser sends them (#1046)
        using HttpResponseMessage logIn = await LogInAsync(FitLifeRoles.Traener).ConfigureAwait(false);
        string page = await _client.GetStringAsync(new Uri("/personale/beskeder", UriKind.Relative)).ConfigureAwait(false);
        List<KeyValuePair<string, string>> fields = HiddenFieldsOfForm(page, "vis-notifikationer");
        fields.Add(new KeyValuePair<string, string>(PortalForms.FieldName(page, "vis-notifikationer", "account-id"), AnnaAccount.ToString()));

        // Act
        using var form = new FormUrlEncodedContent(fields);
        using HttpResponseMessage response = await _client.PostAsync(new Uri("/personale/beskeder", UriKind.Relative), form).ConfigureAwait(false);

        // Assert: one antiforgery token in the form, and the post is answered with the log, not 400
        Assert.Multiple(() =>
        {
            Assert.That(fields.Count(field => string.Equals(field.Key, "__RequestVerificationToken", StringComparison.Ordinal)), Is.EqualTo(1));
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        });
    }

    // The hidden fields of the one form whose _handler is the form name, in page order, duplicates kept
    private static List<KeyValuePair<string, string>> HiddenFieldsOfForm(string page, string formName)
    {
        int handler = page.IndexOf($"name=\"_handler\" value=\"{formName}\"", StringComparison.Ordinal);
        Assert.That(handler, Is.GreaterThanOrEqualTo(0), $"The page has no form named {formName}.");
        int start = page.LastIndexOf("<form", handler, StringComparison.Ordinal);
        int end = page.IndexOf("</form>", handler, StringComparison.Ordinal);
        string formHtml = page[start..end];
        return [.. System.Text.RegularExpressions.Regex.Matches(formHtml, """<input type="hidden" name="(?<name>[^"]+)" value="(?<value>[^"]*)" */?>""", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(1))
            .Select(match => new KeyValuePair<string, string>(WebUtility.HtmlDecode(match.Groups["name"].Value), WebUtility.HtmlDecode(match.Groups["value"].Value)))];
    }

    private async Task<HttpResponseMessage> LogInAsync(string role)
    {
        _factory.Identity.Role = role;
        string page = await _client.GetStringAsync(new Uri("/log-ind", UriKind.Relative)).ConfigureAwait(false);
        Dictionary<string, string> fields = PortalForms.HiddenFields(page);
        fields[PortalForms.FieldName(page, "log-ind", "email")] = "medlem@fitlife.test";
        fields[PortalForms.FieldName(page, "log-ind", "password")] = Password;
        using var form = new FormUrlEncodedContent(fields);
        return await _client.PostAsync(new Uri("/log-ind", UriKind.Relative), form).ConfigureAwait(false);
    }

    private sealed class FakeIdentity : IIdentityClient
    {
        public string Role { get; set; } = FitLifeRoles.Medlem;

        public Task<IReadOnlyList<AccountResponse>> GetAccountsAsync(CancellationToken cancellationToken)
        {
            return Task.FromResult<IReadOnlyList<AccountResponse>>([new AccountResponse(AnnaAccount, "anna@fitlife.test", [FitLifeRoles.Medlem])]);
        }

        public Task GiveTraenerAsync(Guid accountId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("This test gives no role.");
        }

        public Task<TakeTraenerAnswer> TakeTraenerAsync(Guid accountId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("This test takes no role.");
        }

        private static readonly DateTimeOffset ExpiresAt = new(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);

        public Task<CreateAccountAnswer> CreateAccountAsync(CreateAccountRequest request, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The staff page creates no account.");
        }

        public Task<TokenResponse?> LogInAsync(LogInRequest request, CancellationToken cancellationToken)
        {
            // An unsigned token with the role, as the cookie reads it (#774)
            var claims = new Dictionary<string, object>(StringComparer.Ordinal) { [FitLifeJwt.AccountIdClaim] = Guid.NewGuid().ToString(), [FitLifeJwt.RoleClaim] = new[] { Role } };
            string token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor { Claims = claims });
            return Task.FromResult<TokenResponse?>(new TokenResponse(token, ExpiresAt));
        }
    }

    private sealed class FakeNotification : INotificationClient
    {
        public int Calls { get; private set; }

        public string? MemberId { get; private set; }

        public Task<IReadOnlyList<NotificationResponse>> GetForMemberAsync(string memberId, string? accessToken, CancellationToken cancellationToken)
        {
            Calls++;
            MemberId = memberId;
            return Task.FromResult<IReadOnlyList<NotificationResponse>>([]);
        }

        public Task<IReadOnlyList<NotificationResponse>> GetMineAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The staff page reads a chosen member's log, not the caller's own.");
        }

        public Task<ClientResult<int>> SendFromTrainerAsync(Guid? memberId, string text, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The notification log sends nothing.");
        }
    }

    /// <summary>Membership: maps Anna's account to her member id, as <c>GET members/by-account/{accountId}</c> does for staff.</summary>
    private sealed class FakeMembership : IMembershipClient
    {
        public Guid? AccountId { get; private set; }

        public Task<Guid?> GetMemberIdAsync(Guid accountId, CancellationToken cancellationToken)
        {
            AccountId = accountId;
            return Task.FromResult<Guid?>(accountId == AnnaAccount ? AnnaMember : null);
        }

        public Task<IReadOnlyDictionary<Guid, string>> GetNamesAsync(IReadOnlyCollection<Guid> memberIds, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("This page shows no names.");
        }

        public Task<JoinMembershipAnswer> JoinAsync(string? accessToken, string? name, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The notification log only looks up a member id.");
        }

        public Task<MyMembershipResponse?> GetMyMembershipAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The notification log only looks up a member id.");
        }

        public Task<ClientResult<MyMembershipResponse>> PayAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The notification log only looks up a member id.");
        }

        public Task<ClientResult<MyMembershipResponse>> PauseAsync(PauseRequest request, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The notification log only looks up a member id.");
        }

        public Task<ClientResult<MyMembershipResponse>> EndPauseAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The notification log only looks up a member id.");
        }

        public Task<ClientResult<DateOnly>> CancelAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The notification log only looks up a member id.");
        }

        public Task<ClientResult<MyMembershipResponse>> WithdrawCancellationAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The notification log only looks up a member id.");
        }
    }

    private sealed class PortalFactory : WebApplicationFactory<Program>
    {
        public FakeIdentity Identity { get; } = new();

        public FakeMembership Membership { get; } = new();

        public FakeNotification Notifications { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IIdentityClient>(Identity);
                services.AddSingleton<IMembershipClient>(Membership);
                services.AddSingleton<INotificationClient>(Notifications);
            });
        }
    }
}
