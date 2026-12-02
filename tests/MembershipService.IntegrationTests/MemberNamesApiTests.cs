using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FitLife.Authentication;

namespace MembershipService.IntegrationTests;

/// <summary>The name a member gives when joining, and the lookup staff use to show it on a class session (#1024).</summary>
public sealed class MemberNamesApiTests
{
    private readonly MongoDbFixture _mongo;
    private readonly MembershipFactory _factory;

    public MemberNamesApiTests()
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

    [TestCase(FitLifeRoles.Traener)]
    [TestCase(FitLifeRoles.Admin)]
    public async Task GetNames_AsStaff_ReturnsTheNamesOfTheMembersAskedFor(string role)
    {
        // Arrange
        Guid anna = await JoinAs("Anna Holm").ConfigureAwait(false);
        Guid bo = await JoinAs("Bo Lund").ConfigureAwait(false);
        await JoinAs("Not asked for").ConfigureAwait(false);
        using HttpClient staff = ClientFor(TestTokens.ForStaff(TestTokens.NewAccountId(), role));

        // Act
        using HttpResponseMessage response = await GetNames(staff, anna, bo).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await NamesIn(response).ConfigureAwait(false), Is.EquivalentTo(new Dictionary<Guid, string> { [anna] = "Anna Holm", [bo] = "Bo Lund" }));
    }

    [Test]
    public async Task GetNames_ForAMemberWithoutAName_AndForAnUnknownId_LeavesThemOut()
    {
        // Arrange
        Guid nameless = await JoinAs(name: null).ConfigureAwait(false);
        using HttpClient staff = ClientFor(TestTokens.ForStaff(TestTokens.NewAccountId(), FitLifeRoles.Traener));

        // Act
        using HttpResponseMessage response = await GetNames(staff, nameless, Guid.NewGuid()).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await NamesIn(response).ConfigureAwait(false), Is.Empty);
    }

    [Test]
    public async Task GetNames_AsAMember_IsForbidden()
    {
        // Arrange
        using HttpClient member = ClientFor(TestTokens.For(TestTokens.NewAccountId()));

        // Act
        using HttpResponseMessage response = await GetNames(member, Guid.NewGuid()).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task GetNames_WithoutAToken_IsUnauthorized()
    {
        // Arrange
        using HttpClient client = _factory.CreateClient();

        // Act
        using HttpResponseMessage response = await GetNames(client, Guid.NewGuid()).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task Join_WithANameOver100Characters_IsABadRequest()
    {
        // Arrange
        using HttpClient client = ClientFor(TestTokens.For(TestTokens.NewAccountId()));

        // Act
        using HttpResponseMessage response = await Join(client, new string('a', 101)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    private async Task<Guid> JoinAs(string? name)
    {
        using HttpClient client = ClientFor(TestTokens.For(TestTokens.NewAccountId()));
        using HttpResponseMessage response = await Join(client, name).ConfigureAwait(false);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        using JsonDocument body = await Body(response).ConfigureAwait(false);
        return body.RootElement.GetProperty("memberId").GetGuid();
    }

    private static Task<HttpResponseMessage> Join(HttpClient client, string? name)
    {
        return client.PostAsJsonAsync(new Uri("/members", UriKind.Relative), new { name });
    }

    private static Task<HttpResponseMessage> GetNames(HttpClient client, params Guid[] memberIds)
    {
        string query = string.Join('&', memberIds.Select(id => $"memberId={id}"));
        return client.GetAsync(new Uri($"/members/names?{query}", UriKind.Relative));
    }

    private static async Task<Dictionary<Guid, string?>> NamesIn(HttpResponseMessage response)
    {
        using JsonDocument body = await Body(response).ConfigureAwait(false);
        return body.RootElement.EnumerateArray().ToDictionary(
            member => member.GetProperty("memberId").GetGuid(),
            member => member.GetProperty("name").GetString());
    }

    private static async Task<JsonDocument> Body(HttpResponseMessage response)
    {
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
    }

    private HttpClient ClientFor(string token)
    {
        HttpClient client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
