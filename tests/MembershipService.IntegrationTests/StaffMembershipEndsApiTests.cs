using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using FitLife.Authentication;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace MembershipService.IntegrationTests;

/// <summary>
/// The Personalemedlemskab ends the day the account's last staff role is taken away (#1162): Membership learns it from the
/// account's own token, which no longer holds Træner or Admin. Staff looking up another account change nothing. A token
/// written before the Personalemedlemskab started doesn't end it (#1335): the test tokens are written a minute before the
/// request, so a Personalemedlemskab that a token without a staff role ends is started on a clock that stands ten minutes
/// before the tests started.
/// </summary>
public sealed class StaffMembershipEndsApiTests
{
    private readonly MongoDbFixture _mongo;
    private readonly MembershipFactory _factory;
    private readonly FakeTimeProvider _tenMinutesBefore = new(TimeProvider.System.GetUtcNow().AddMinutes(-10));
    private WebApplicationFactory<Program>? _startedEarlier;

    public StaffMembershipEndsApiTests()
    {
        _mongo = new MongoDbFixture();
        _factory = new MembershipFactory(_mongo);
    }

    [OneTimeSetUp]
    public async Task StartMongoDb()
    {
        await _mongo.StartAsync().ConfigureAwait(false);
        _startedEarlier = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(_tenMinutesBefore)));
    }

    [OneTimeTearDown]
    public async Task Stop()
    {
        if (_startedEarlier is not null)
        {
            await _startedEarlier.DisposeAsync().ConfigureAwait(false);
        }

        await _factory.DisposeAsync().ConfigureAwait(false);
        await _mongo.DisposeAsync().ConfigureAwait(false);
    }

    [TestCase(FitLifeRoles.Traener)]
    [TestCase(FitLifeRoles.Admin)]
    public async Task GetMine_AfterTheStaffRoleIsTaken_IsAfsluttet(string role)
    {
        // Arrange: the account had its Personalemedlemskab; then an Admin took the role, so its new token, written after the
        // Personalemedlemskab started (#1335), holds Medlem only
        WebApplicationFactory<Program> app = _startedEarlier ?? throw new InvalidOperationException("MongoDB isn't started");
        string accountId = TestTokens.NewAccountId();
        using (HttpClient staff = ClientFor(app, TestTokens.ForStaff(accountId, role)))
        {
            using HttpResponseMessage asStaff = await GetMine(staff).ConfigureAwait(false);
            Assert.That(asStaff.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        using HttpClient formerStaff = ClientFor(app, TestTokens.For(accountId));

        // Act
        using HttpResponseMessage response = await GetMine(formerStaff).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using JsonDocument body = await Body(response).ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(body.RootElement.GetProperty("membershipStatus").GetString(), Is.EqualTo("Ended"));
            Assert.That(body.RootElement.GetProperty("isActive").GetBoolean(), Is.False);
        });
    }

    [Test]
    public async Task GetMine_WithATokenWrittenBeforeTheStaffMembershipStarted_IsStillActive()
    {
        // Arrange (#1335): the Personalemedlemskab starts now; the account's other token, written a minute ago without a staff
        // role and still valid, looks up the membership
        string accountId = TestTokens.NewAccountId();
        using (HttpClient staff = ClientFor(TestTokens.ForStaff(accountId, FitLifeRoles.Traener)))
        {
            using HttpResponseMessage asStaff = await GetMine(staff).ConfigureAwait(false);
            Assert.That(asStaff.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        using HttpClient olderToken = ClientFor(TestTokens.For(accountId));

        // Act
        using HttpResponseMessage response = await GetMine(olderToken).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using JsonDocument body = await Body(response).ConfigureAwait(false);
        Assert.That(body.RootElement.GetProperty("membershipStatus").GetString(), Is.EqualTo("Active"));
    }

    [Test]
    public async Task GetByAccount_AsAnotherStaffAccount_LeavesTheStaffMembershipActive()
    {
        // Arrange: a Træner with a Personalemedlemskab, looked up by an Admin (the notification log, #894)
        string traenerId = TestTokens.NewAccountId();
        using (HttpClient traener = ClientFor(TestTokens.ForStaff(traenerId, FitLifeRoles.Traener)))
        {
            using HttpResponseMessage asStaff = await GetMine(traener).ConfigureAwait(false);
            Assert.That(asStaff.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        using HttpClient admin = ClientFor(TestTokens.ForStaff(TestTokens.NewAccountId(), FitLifeRoles.Admin));

        // Act
        using HttpResponseMessage response = await admin.GetAsync(new Uri($"/members/by-account/{traenerId}", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using JsonDocument body = await Body(response).ConfigureAwait(false);
        Assert.That(body.RootElement.GetProperty("isActive").GetBoolean(), Is.True);
    }

    private static Task<HttpResponseMessage> GetMine(HttpClient client)
    {
        return client.GetAsync(new Uri("/members/me", UriKind.Relative));
    }

    private HttpClient ClientFor(string token)
    {
        return ClientFor(_factory, token);
    }

    private static HttpClient ClientFor(WebApplicationFactory<Program> app, string token)
    {
        HttpClient client = app.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task<JsonDocument> Body(HttpResponseMessage response)
    {
        string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        return JsonDocument.Parse(json);
    }
}
