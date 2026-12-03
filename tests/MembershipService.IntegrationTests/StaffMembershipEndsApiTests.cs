using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using FitLife.Authentication;

namespace MembershipService.IntegrationTests;

/// <summary>
/// The Personalemedlemskab ends the day the account's last staff role is taken away (#1162): Membership learns it from the
/// account's own token, which no longer holds Træner or Admin. Staff looking up another account change nothing.
/// </summary>
public sealed class StaffMembershipEndsApiTests
{
    private readonly MongoDbFixture _mongo;
    private readonly MembershipFactory _factory;

    public StaffMembershipEndsApiTests()
    {
        _mongo = new MongoDbFixture();
        _factory = new MembershipFactory(_mongo);
    }

    [OneTimeSetUp]
    public async Task StartMongoDb()
    {
        await _mongo.StartAsync().ConfigureAwait(false);
    }

    [OneTimeTearDown]
    public async Task Stop()
    {
        await _factory.DisposeAsync().ConfigureAwait(false);
        await _mongo.DisposeAsync().ConfigureAwait(false);
    }

    [TestCase(FitLifeRoles.Traener)]
    [TestCase(FitLifeRoles.Admin)]
    public async Task GetMine_AfterTheStaffRoleIsTaken_IsAfsluttet(string role)
    {
        // Arrange: the account had its Personalemedlemskab; then an Admin took the role, so its new token holds Medlem only
        string accountId = TestTokens.NewAccountId();
        using (HttpClient staff = ClientFor(TestTokens.ForStaff(accountId, role)))
        {
            using HttpResponseMessage asStaff = await GetMine(staff).ConfigureAwait(false);
            Assert.That(asStaff.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        using HttpClient formerStaff = ClientFor(TestTokens.For(accountId));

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
        HttpClient client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task<JsonDocument> Body(HttpResponseMessage response)
    {
        string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        return JsonDocument.Parse(json);
    }
}
