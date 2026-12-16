using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using FitLife.Authentication;
using FitLife.Health;

namespace MembershipService.IntegrationTests;

/// <summary>Joining with a token, and the lookup by account id that other services use (#170).</summary>
public sealed class MemberApiTests
{
    private readonly MongoDbFixture _mongo;
    private readonly MembershipFactory _factory;

    public MemberApiTests()
    {
        // The factory reads the container's port when the first client is created, after StartMongoDb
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

    [Test]
    public async Task Join_WithAToken_CreatesAnActiveMember()
    {
        // Arrange
        using HttpClient client = ClientFor(TestTokens.For(TestTokens.NewAccountId()));

        // Act
        using HttpResponseMessage response = await Join(client).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        using JsonDocument body = await Body(response).ConfigureAwait(false);
        Assert.That(body.RootElement.GetProperty("membershipStatus").GetString(), Is.EqualTo("Active"));
        Assert.That(body.RootElement.GetProperty("memberId").GetGuid(), Is.Not.EqualTo(Guid.Empty));
    }

    [Test]
    public async Task Join_WhenAccountIsAlreadyAMember_IsRejected()
    {
        // Arrange
        using HttpClient client = ClientFor(TestTokens.For(TestTokens.NewAccountId()));
        using HttpResponseMessage first = await Join(client).ConfigureAwait(false);

        // Act
        using HttpResponseMessage second = await Join(client).ConfigureAwait(false);

        // Assert
        Assert.That(second.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
    }

    [Test]
    public async Task Join_WhenAccountIsAlreadyAMember_ReturnsConflictWithTheCode()
    {
        // Arrange
        using HttpClient client = ClientFor(TestTokens.For(TestTokens.NewAccountId()));
        using HttpResponseMessage first = await Join(client).ConfigureAwait(false);

        // Act
        using HttpResponseMessage second = await Join(client).ConfigureAwait(false);

        // Assert
        Assert.That((second.StatusCode, await CodeOf(second).ConfigureAwait(false)), Is.EqualTo((HttpStatusCode.Conflict, "AccountIsAlreadyAMember")));
    }

    [Test]
    public async Task Join_WithAToken_PointsAtTheLookupForTheAccount()
    {
        // Arrange
        string accountId = TestTokens.NewAccountId();
        using HttpClient client = ClientFor(TestTokens.For(accountId));

        // Act
        using HttpResponseMessage response = await Join(client).ConfigureAwait(false);

        // Assert
        Assert.That(response.Headers.Location?.ToString(), Is.EqualTo($"/members/by-account/{accountId}"));
    }

    [Test]
    public async Task Join_WhenAccountIsAlreadyAMember_AnswersWithProblemDetails()
    {
        // Arrange
        using HttpClient client = ClientFor(TestTokens.For(TestTokens.NewAccountId()));
        using HttpResponseMessage first = await Join(client).ConfigureAwait(false);

        // Act
        using HttpResponseMessage second = await Join(client).ConfigureAwait(false);

        // Assert
        Assert.That(second.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        using JsonDocument body = await Body(second).ConfigureAwait(false);
        Assert.That(body.RootElement.GetProperty("status").GetInt32(), Is.EqualTo(409));
        Assert.That(body.RootElement.GetProperty("title").GetString(), Is.EqualTo("The account is already a member"));
    }

    [Test]
    public async Task Join_WithATokenWithoutAnAccountId_ReturnsUnauthorized()
    {
        // Arrange
        using HttpClient client = ClientFor(TestTokens.WithoutAccountId());

        // Act
        using HttpResponseMessage response = await Join(client).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task Join_WithoutAToken_ReturnsUnauthorized()
    {
        // Arrange
        using HttpClient client = _factory.CreateClient();

        // Act
        using HttpResponseMessage response = await Join(client).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task Join_WithATokenSignedWithAnotherKey_ReturnsUnauthorized()
    {
        // Arrange
        using HttpClient client = ClientFor(TestTokens.For(TestTokens.NewAccountId(), key: TestTokens.OtherKey));

        // Act
        using HttpResponseMessage response = await Join(client).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task GetByAccount_AfterJoining_ReturnsTheMemberIdAndActive()
    {
        // Arrange
        string accountId = TestTokens.NewAccountId();
        using HttpClient client = ClientFor(TestTokens.For(accountId));
        using HttpResponseMessage joined = await Join(client).ConfigureAwait(false);
        using JsonDocument joinedBody = await Body(joined).ConfigureAwait(false);
        Guid memberId = joinedBody.RootElement.GetProperty("memberId").GetGuid();

        // Act
        using HttpResponseMessage response = await client.GetAsync(new Uri($"/members/by-account/{accountId}", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using JsonDocument body = await Body(response).ConfigureAwait(false);
        Assert.That(body.RootElement.GetProperty("memberId").GetGuid(), Is.EqualTo(memberId));
        Assert.That(body.RootElement.GetProperty("isActive").GetBoolean(), Is.True);
    }

    [Test]
    public async Task GetByAccount_ForAnUnknownAccount_ReturnsNotFound()
    {
        // Arrange
        using HttpClient client = ClientFor(TestTokens.For(TestTokens.NewAccountId()));

        // Act
        using HttpResponseMessage response = await client.GetAsync(new Uri($"/members/by-account/{TestTokens.NewAccountId()}", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task GetByAccount_ForAnotherMembersAccount_ReturnsNotFound()
    {
        // Arrange
        string otherAccountId = TestTokens.NewAccountId();
        using (HttpClient otherMember = ClientFor(TestTokens.For(otherAccountId)))
        {
            using HttpResponseMessage joined = await Join(otherMember).ConfigureAwait(false);
        }

        using HttpClient client = ClientFor(TestTokens.For(TestTokens.NewAccountId()));

        // Act
        using HttpResponseMessage response = await client.GetAsync(new Uri($"/members/by-account/{otherAccountId}", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    // Staff are always members, free of charge (#1140): Booking's lookup with a Træner's or Admin's own token finds an active
    // membership, so staff reserve without joining through Bliv medlem
    [TestCase(FitLifeRoles.Traener)]
    [TestCase(FitLifeRoles.Admin)]
    public async Task GetByAccount_AsStaffForTheirOwnAccount_ReturnsAnActiveMembership(string role)
    {
        // Arrange
        string accountId = TestTokens.NewAccountId();
        using HttpClient staff = ClientFor(TestTokens.ForStaff(accountId, role));

        // Act
        using HttpResponseMessage response = await staff.GetAsync(new Uri($"/members/by-account/{accountId}", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using JsonDocument body = await Body(response).ConfigureAwait(false);
        Assert.That(body.RootElement.GetProperty("isActive").GetBoolean(), Is.True);
    }

    [TestCase(FitLifeRoles.Traener)]
    [TestCase(FitLifeRoles.Admin)]
    public async Task GetMine_AsStaff_IsAFreeStaffMembership(string role)
    {
        // Arrange
        using HttpClient staff = ClientFor(TestTokens.ForStaff(TestTokens.NewAccountId(), role));

        // Act
        using HttpResponseMessage response = await staff.GetAsync(new Uri("/members/me", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using JsonDocument body = await Body(response).ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(body.RootElement.GetProperty("membershipType").GetString(), Is.EqualTo("Staff"));
            Assert.That(body.RootElement.GetProperty("membershipStatus").GetString(), Is.EqualTo("Active"));
            Assert.That(body.RootElement.GetProperty("owesFee").GetBoolean(), Is.False);
        });
    }

    [TestCase(FitLifeRoles.Traener)]
    [TestCase(FitLifeRoles.Admin)]
    public async Task GetByAccount_AsStaffForAMembersAccount_ReturnsTheMemberId(string role)
    {
        // Arrange: staff map a chosen account to its member id for the notification log (#894)
        string memberAccountId = TestTokens.NewAccountId();
        Guid memberId;
        using (HttpClient member = ClientFor(TestTokens.For(memberAccountId)))
        {
            using HttpResponseMessage joined = await Join(member).ConfigureAwait(false);
            using JsonDocument body = await Body(joined).ConfigureAwait(false);
            memberId = body.RootElement.GetProperty("memberId").GetGuid();
        }

        using HttpClient staff = ClientFor(TestTokens.ForStaff(TestTokens.NewAccountId(), role));

        // Act
        using HttpResponseMessage response = await staff.GetAsync(new Uri($"/members/by-account/{memberAccountId}", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using JsonDocument answer = await Body(response).ConfigureAwait(false);
        Assert.That(answer.RootElement.GetProperty("memberId").GetGuid(), Is.EqualTo(memberId));
    }

    [Test]
    public async Task GetByAccount_WithoutAToken_ReturnsUnauthorized()
    {
        // Arrange
        using HttpClient client = _factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.GetAsync(new Uri($"/members/by-account/{TestTokens.NewAccountId()}", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task GetMine_AfterJoining_ReturnsTheMembership()
    {
        // Arrange
        using HttpClient client = ClientFor(TestTokens.For(TestTokens.NewAccountId()));
        // The start is today's Danish date (#1295): between Danish and UTC midnight the UTC date is a day behind
        DateOnly before = DanishDate.Today(TimeProvider.System);
        using HttpResponseMessage joined = await Join(client).ConfigureAwait(false);
        DateOnly after = DanishDate.Today(TimeProvider.System);
        using JsonDocument joinedBody = await Body(joined).ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await GetMine(client).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using JsonDocument body = await Body(response).ConfigureAwait(false);
        JsonElement mine = body.RootElement;
        Assert.That(mine.GetProperty("memberId").GetGuid(), Is.EqualTo(joinedBody.RootElement.GetProperty("memberId").GetGuid()));
        Assert.That(mine.GetProperty("membershipType").GetString(), Is.EqualTo("Standard"));
        Assert.That(mine.GetProperty("membershipStatus").GetString(), Is.EqualTo(joinedBody.RootElement.GetProperty("membershipStatus").GetString()));
        Assert.That(mine.GetProperty("isActive").GetBoolean(), Is.EqualTo(joinedBody.RootElement.GetProperty("isActive").GetBoolean()));
        Assert.That(DateOnly.Parse(mine.GetProperty("startDate").GetString() ?? string.Empty, CultureInfo.InvariantCulture), Is.InRange(before, after));
    }

    [Test]
    public async Task GetMine_WhenTheAccountHasNotJoined_ReturnsNotFound()
    {
        // Arrange
        using HttpClient client = ClientFor(TestTokens.For(TestTokens.NewAccountId()));

        // Act
        using HttpResponseMessage response = await GetMine(client).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task GetMine_WithoutAToken_ReturnsUnauthorized()
    {
        // Arrange
        using HttpClient client = _factory.CreateClient();

        // Act
        using HttpResponseMessage response = await GetMine(client).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task GetMine_WithATokenSignedWithAnotherKey_ReturnsUnauthorized()
    {
        // Arrange
        using HttpClient client = ClientFor(TestTokens.For(TestTokens.NewAccountId(), key: TestTokens.OtherKey));

        // Act
        using HttpResponseMessage response = await GetMine(client).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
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

    private static Task<HttpResponseMessage> Join(HttpClient client)
    {
        return client.PostAsync(new Uri("/members", UriKind.Relative), content: null);
    }

    // The problem details' code, or null when the answer isn't problem details or has no code
    private static async Task<string?> CodeOf(HttpResponseMessage response)
    {
        if (!string.Equals(response.Content.Headers.ContentType?.MediaType, "application/problem+json", StringComparison.Ordinal))
        {
            return null;
        }

        using JsonDocument body = await Body(response).ConfigureAwait(false);
        if (!body.RootElement.TryGetProperty("code", out JsonElement code))
        {
            return null;
        }

        return code.GetString();
    }

    private static async Task<JsonDocument> Body(HttpResponseMessage response)
    {
        string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        return JsonDocument.Parse(json);
    }
}
