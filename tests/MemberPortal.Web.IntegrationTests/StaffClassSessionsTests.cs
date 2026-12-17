using System.Net;
using System.Text.RegularExpressions;
using FitLife.Authentication;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Clients.Identity;
using MemberPortal.Web.Clients.Training;
using MemberPortal.Web.Components.Pages;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using NUnit.Framework;

namespace MemberPortal.Web.IntegrationTests;

/// <summary>
/// <c>/personale/hold</c> through the real pipeline (#739): only a Træner or Admin gets in, by the roles the log-in put in the
/// cookie (#774), and "Flyt" posts its own class session's form with the new start.
/// </summary>
[TestFixture]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed partial class StaffClassSessionsTests : IDisposable
{
    private const string Page = "/personale/hold";
    private static readonly DateTimeOffset Start = new(2026, 12, 3, 17, 30, 0, TimeSpan.FromHours(1));
    private static readonly ClassSessionResponse First = Session(new Guid("11111111-1111-4111-8111-111111111111"));
    private static readonly ClassSessionResponse Second = Session(new Guid("22222222-2222-4222-8222-222222222222"));

    private readonly PortalFactory _factory = new();
    private readonly HttpClient _client;

    public StaffClassSessionsTests()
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
    public async Task StaffClassSessions_WithoutLogIn_RedirectsToLogInd()
    {
        // Act
        using HttpResponseMessage response = await _client.GetAsync(new Uri(Page, UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(PortalForms.RedirectPath(_client, response), Is.EqualTo("/log-ind"));
    }

    [Test]
    public async Task StaffClassSessions_AsAMember_RedirectsToIngenAdgang()
    {
        // Arrange
        using HttpResponseMessage logIn = await LogInAsync(FitLifeRoles.Medlem).ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await _client.GetAsync(new Uri(Page, UriKind.Relative)).ConfigureAwait(false);

        // Assert: the cookie sends a member to the portal's own page (#896), and Booking is never asked
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(PortalForms.RedirectPath(_client, response), Is.EqualTo(PortalRoutes.AccessDenied));
        Assert.That(_factory.Booking.Calls, Is.Zero);
    }

    [Test]
    public async Task StaffClassSessions_AsAMember_EndsOnAPageWithTheLayoutAndOneSentence()
    {
        // Arrange
        using HttpResponseMessage logIn = await LogInAsync(FitLifeRoles.Medlem).ConfigureAwait(false);
        using HttpResponseMessage refused = await _client.GetAsync(new Uri(Page, UriKind.Relative)).ConfigureAwait(false);

        // Act: follow the redirect, as the browser does
        using HttpResponseMessage response = await _client.GetAsync(refused.Headers.Location).ConfigureAwait(false);

        // Assert: the layout's nav, one h1, the sentence and a way back (#896)
        string page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(page, Does.Contain("fitlife</a>"));
            Assert.That(Regex.Count(page, "<h1[ >]"), Is.EqualTo(1));
            Assert.That(page, Does.Contain($">{AccessDeniedTexts.Heading}</h1>"));
            Assert.That(page, Does.Contain(AccessDeniedTexts.Sentence));
            Assert.That(page, Does.Contain($"href=\"{PortalRoutes.Dashboard}\""));
        });
    }

    [Test]
    public async Task StaffClassSessions_AsTraener_ShowsTheForm()
    {
        // Arrange
        using HttpResponseMessage logIn = await LogInAsync(FitLifeRoles.Traener).ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await _client.GetAsync(new Uri(Page, UriKind.Relative)).ConfigureAwait(false);

        // Assert
        string page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(page, Does.Contain("Planlæg hold").And.Contain("Spinning"));
            Assert.That(FormNames(page), Does.Contain("planlaeg-hold"));
        });
    }

    [Test]
    public async Task StaffClassSessions_AsAdmin_ShowsTheForm()
    {
        // Arrange
        using HttpResponseMessage logIn = await LogInAsync(FitLifeRoles.Admin).ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await _client.GetAsync(new Uri(Page, UriKind.Relative)).ConfigureAwait(false);

        // Assert
        string page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(page, Does.Contain("Planlæg hold").And.Contain("Spinning"));
            Assert.That(FormNames(page), Does.Contain("planlaeg-hold"));
        });
    }

    [Test]
    public async Task StaffClassSessions_Flyt_PostsTheNewStartOfThatClassSession()
    {
        // Arrange
        using HttpResponseMessage logIn = await LogInAsync(FitLifeRoles.Traener).ConfigureAwait(false);
        string page = await _client.GetStringAsync(new Uri(Page, UriKind.Relative)).ConfigureAwait(false);
        Dictionary<string, string> fields = PortalForms.HiddenFields(page);

        // Act: what the browser sends for the second class session's "Flyt": that form's name, the new start and the token
        fields["_handler"] = FormNames(page).Single(name => name.StartsWith("flyt", StringComparison.Ordinal) && name.Contains(Second.Id.ToString(), StringComparison.Ordinal));
        fields["NewStart"] = "2026-12-04T09:15";
        using var form = new FormUrlEncodedContent(fields);
        using HttpResponseMessage response = await _client.PostAsync(new Uri(Page, UriKind.Relative), form).ConfigureAwait(false);

        // Assert
        string answer = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(_factory.Booking.Moved, Is.EqualTo(new[] { (Second.Id, new DateTimeOffset(2026, 12, 4, 9, 15, 0, TimeSpan.FromHours(1))) }));
            Assert.That(answer, Does.Contain("Holdets starttid er flyttet."));
        });
    }

    [Test]
    public async Task StaffClassSessions_RetPladser_PostsTheNewCapacityOfThatClassSession()
    {
        // Arrange
        using HttpResponseMessage logIn = await LogInAsync(FitLifeRoles.Traener).ConfigureAwait(false);
        string page = await _client.GetStringAsync(new Uri(Page, UriKind.Relative)).ConfigureAwait(false);
        Dictionary<string, string> fields = PortalForms.HiddenFields(page);

        // Act: what the browser sends for the second class session's "Ret pladser": that form's name, the number and the token (#1029)
        fields["_handler"] = FormNames(page).Single(name => name.StartsWith("pladser", StringComparison.Ordinal) && name.Contains(Second.Id.ToString(), StringComparison.Ordinal));
        fields["NewCapacity"] = "25";
        using var form = new FormUrlEncodedContent(fields);
        using HttpResponseMessage response = await _client.PostAsync(new Uri(Page, UriKind.Relative), form).ConfigureAwait(false);

        // Assert
        string answer = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(_factory.Booking.CapacityChanges, Is.EqualTo(new[] { (Second.Id, 25) }));
            Assert.That(answer, Does.Contain("Holdets pladser er ændret."));
        });
    }

    [Test]
    public async Task StaffClassSessions_RetPladser_WithoutTheAntiforgeryToken_IsRefused()
    {
        // Arrange
        using HttpResponseMessage logIn = await LogInAsync(FitLifeRoles.Traener).ConfigureAwait(false);
        string page = await _client.GetStringAsync(new Uri(Page, UriKind.Relative)).ConfigureAwait(false);
        var fields = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["_handler"] = FormNames(page).Single(name => name.StartsWith("pladser", StringComparison.Ordinal) && name.Contains(First.Id.ToString(), StringComparison.Ordinal)),
            ["NewCapacity"] = "25",
        };

        // Act
        using var form = new FormUrlEncodedContent(fields);
        using HttpResponseMessage response = await _client.PostAsync(new Uri(Page, UriKind.Relative), form).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(_factory.Booking.CapacityChanges, Is.Empty);
        });
    }

    [Test]
    public async Task StaffClassSessions_PlanlaegHold_WithTheFieldsTheBrowserSends_SchedulesTheClassSession()
    {
        // Arrange
        using HttpResponseMessage logIn = await LogInAsync(FitLifeRoles.Traener).ConfigureAwait(false);
        string page = await _client.GetStringAsync(new Uri(Page, UriKind.Relative)).ConfigureAwait(false);
        Dictionary<string, string> fields = PortalForms.HiddenFields(page);

        // Act: the inputs' names as the page renders them, which is what a browser posts
        fields["_handler"] = "planlaeg-hold";
        fields[PortalForms.FieldName(page, "planlaeg-hold", "center")] = First.CenterId.ToString();
        fields[PortalForms.FieldName(page, "planlaeg-hold", "class-type")] = First.ClassTypeId.ToString();
        fields[PortalForms.FieldName(page, "planlaeg-hold", "instructor")] = "Louise";
        fields[PortalForms.FieldName(page, "planlaeg-hold", "starts-at")] = "2026-12-04T09:15";
        fields[PortalForms.FieldName(page, "planlaeg-hold", "duration")] = "45";
        fields[PortalForms.FieldName(page, "planlaeg-hold", "capacity")] = "12";
        using var form = new FormUrlEncodedContent(fields);
        using HttpResponseMessage response = await _client.PostAsync(new Uri(Page, UriKind.Relative), form).ConfigureAwait(false);

        // Assert
        string answer = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.Multiple(() =>
        {
            Assert.That(page, Does.Contain("name=\"Fields.CenterId\""));
            Assert.That(_factory.Booking.Scheduled.Select(request => (request.CenterId, request.InstructorName)), Is.EqualTo(new[] { (First.CenterId, "Louise") }));
            Assert.That(answer, Does.Contain("Holdet er planlagt."));
        });
    }

    [Test]
    public async Task StaffClassSessions_Aflys_WithoutTheAntiforgeryToken_IsRefused()
    {
        // Arrange
        using HttpResponseMessage logIn = await LogInAsync(FitLifeRoles.Admin).ConfigureAwait(false);
        string page = await _client.GetStringAsync(new Uri(Page, UriKind.Relative)).ConfigureAwait(false);
        var fields = new Dictionary<string, string>(StringComparer.Ordinal) { ["_handler"] = FormNames(page).First(name => name.StartsWith("aflys", StringComparison.Ordinal)) };

        // Act
        using var form = new FormUrlEncodedContent(fields);
        using HttpResponseMessage response = await _client.PostAsync(new Uri(Page, UriKind.Relative), form).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(_factory.Booking.Cancelled, Is.Empty);
        });
    }

    private async Task<HttpResponseMessage> LogInAsync(string role)
    {
        _factory.Identity.Role = role;
        string page = await _client.GetStringAsync(new Uri("/log-ind", UriKind.Relative)).ConfigureAwait(false);
        Dictionary<string, string> fields = PortalForms.HiddenFields(page);
        fields[PortalForms.FieldName(page, "log-ind", "email")] = "personale@fitlife.test";
        fields[PortalForms.FieldName(page, "log-ind", "password")] = "hemmelig-adgangskode";
        using var form = new FormUrlEncodedContent(fields);
        return await _client.PostAsync(new Uri("/log-ind", UriKind.Relative), form).ConfigureAwait(false);
    }

    // Every form's name on the page: Blazor writes it as the hidden field _handler, once per form
    private static List<string> FormNames(string page)
    {
        return [.. HandlerField().Matches(page).Select(match => WebUtility.HtmlDecode(match.Groups["name"].Value))];
    }

    private static ClassSessionResponse Session(Guid id)
    {
        return new ClassSessionResponse(id, Guid.NewGuid(), "FitLife Aarhus", Guid.NewGuid(), "Spinning", "Louise", Start, 60, 20, 12, IsCancelled: false);
    }

    [GeneratedRegex("""<input type="hidden" name="_handler" value="(?<name>[^"]*)" */?>""", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex HandlerField();

    private sealed class PortalFactory : WebApplicationFactory<Program>
    {
        public FakeIdentity Identity { get; } = new();

        public FakeBooking Booking { get; } = new();

        public FakeTraining Training { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IIdentityClient>(Identity);
                services.AddSingleton<IBookingClient>(Booking);
                services.AddSingleton<IMyClassSessionsClient>(new FakeMyClassSessions());
                services.AddSingleton<ITrainingClient>(Training);
            });
        }
    }

    /// <summary>Identity: logs anybody in with a token that carries <see cref="Role"/>, as Identity's does.</summary>
    private sealed class FakeIdentity : IIdentityClient
    {
        public string Role { get; set; } = FitLifeRoles.Medlem;

        public Task<CreateAccountAnswer> CreateAccountAsync(CreateAccountRequest request, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The staff page creates no account.");
        }

        public Task<TokenResponse?> LogInAsync(LogInRequest request, CancellationToken cancellationToken)
        {
            var claims = new Dictionary<string, object>(StringComparer.Ordinal) { [FitLifeJwt.AccountIdClaim] = Guid.NewGuid().ToString(), [FitLifeJwt.RoleClaim] = new[] { Role } };
            string token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor { Claims = claims });
            return Task.FromResult<TokenResponse?>(new TokenResponse(token, new DateTimeOffset(2030, 1, 1, 12, 0, 0, TimeSpan.FromHours(1))));
        }

        public Task<IReadOnlyList<AccountResponse>> GetAccountsAsync(CancellationToken cancellationToken)
        {
            // An Admin chooses a Træner's account here (#1143)
            return Task.FromResult<IReadOnlyList<AccountResponse>>([]);
        }

        public Task GiveTraenerAsync(Guid accountId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The staff page gives no role.");
        }

        public Task<TakeTraenerAnswer> TakeTraenerAsync(Guid accountId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The staff page takes no role.");
        }
    }
}
