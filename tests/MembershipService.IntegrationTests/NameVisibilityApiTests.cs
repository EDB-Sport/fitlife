using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FitLife.Authentication;

namespace MembershipService.IntegrationTests;

/// <summary>A member chooses whether other members see their first name, and sees the first names of those who chose it (#1145).</summary>
public sealed class NameVisibilityApiTests
{
    private readonly MongoDbFixture _mongo;
    private readonly MembershipFactory _factory;

    public NameVisibilityApiTests()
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
    public async Task GetMine_BeforeAnyChoice_SaysTheFirstNameIsHidden()
    {
        // Arrange
        using HttpClient client = NewAccount();
        await Join(client, "Anna Holm").ConfigureAwait(false);

        // Act
        bool shows = await ShowsFirstName(client).ConfigureAwait(false);

        // Assert
        Assert.That(shows, Is.False);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task PutNameVisibility_StoresTheChoice(bool visible)
    {
        // Arrange
        using HttpClient client = NewAccount();
        await Join(client, "Anna Holm").ConfigureAwait(false);
        using HttpResponseMessage first = await Choose(client, !visible).ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await Choose(client, visible).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(await ShowsFirstName(client).ConfigureAwait(false), Is.EqualTo(visible));
    }

    [Test]
    public async Task PutNameVisibility_WithoutAChoice_IsABadRequest()
    {
        // Arrange
        using HttpClient client = NewAccount();
        await Join(client, "Anna Holm").ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await client.PutAsJsonAsync(Choice, new { }).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task PutNameVisibility_ForAnAccountThatHasNotJoined_IsNotFound()
    {
        // Arrange
        using HttpClient client = NewAccount();

        // Act
        using HttpResponseMessage response = await Choose(client, visible: true).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task PutNameVisibility_WithoutAToken_IsUnauthorized()
    {
        // Arrange
        using HttpClient client = _factory.CreateClient();

        // Act
        using HttpResponseMessage response = await Choose(client, visible: true).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task GetFirstNames_AsAMember_ReturnsOnlyTheFirstNamesOfThoseWhoChoseIt()
    {
        // Arrange
        Guid bo = await JoinAndChoose("Bo Lund", visible: true).ConfigureAwait(false);
        Guid anna = await JoinAndChoose("Anna Holm", visible: true).ConfigureAwait(false);
        Guid hidden = await JoinAndChoose("Carl Dam", visible: false).ConfigureAwait(false);
        Guid nameless = await JoinAndChoose(name: null, visible: true).ConfigureAwait(false);
        using HttpClient member = NewAccount();

        // Act
        using HttpResponseMessage response = await GetFirstNames(member, bo, anna, hidden, nameless, Guid.NewGuid()).ConfigureAwait(false);

        // Assert
        List<string>? names = await response.Content.ReadFromJsonAsync<List<string>>().ConfigureAwait(false);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(string.Join(", ", names ?? []), Is.EqualTo("Anna, Bo"));
    }

    [Test]
    public async Task GetFirstNames_AsAMember_NeverContainsALastNameOrAnId()
    {
        // Arrange
        Guid anna = await JoinAndChoose("Anna Holm", visible: true).ConfigureAwait(false);
        using HttpClient member = NewAccount();

        // Act
        using HttpResponseMessage response = await GetFirstNames(member, anna).ConfigureAwait(false);

        // Assert
        string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        Assert.That(body, Does.Not.Contain("Holm").And.Not.Contain(anna.ToString()));
    }

    [Test]
    public async Task GetFirstNames_WithoutTheRoleMedlem_IsForbidden()
    {
        // Arrange
        using HttpClient trainer = ClientFor(TestTokens.For(TestTokens.NewAccountId(), FitLifeRoles.Traener));

        // Act
        using HttpResponseMessage response = await GetFirstNames(trainer, Guid.NewGuid()).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task GetFirstNames_WithoutAToken_IsUnauthorized()
    {
        // Arrange
        using HttpClient client = _factory.CreateClient();

        // Act
        using HttpResponseMessage response = await GetFirstNames(client, Guid.NewGuid()).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    private static Uri Choice => new("/members/me/name-visibility", UriKind.Relative);

    private async Task<Guid> JoinAndChoose(string? name, bool visible)
    {
        using HttpClient client = NewAccount();
        Guid memberId = await Join(client, name).ConfigureAwait(false);
        using HttpResponseMessage response = await Choose(client, visible).ConfigureAwait(false);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        return memberId;
    }

    private static async Task<Guid> Join(HttpClient client, string? name)
    {
        using HttpResponseMessage response = await client.PostAsJsonAsync(new Uri("/members", UriKind.Relative), new { name }).ConfigureAwait(false);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        using JsonDocument body = await Body(response).ConfigureAwait(false);
        return body.RootElement.GetProperty("memberId").GetGuid();
    }

    private static Task<HttpResponseMessage> Choose(HttpClient client, bool visible)
    {
        return client.PutAsJsonAsync(Choice, new { visible });
    }

    private static async Task<bool> ShowsFirstName(HttpClient client)
    {
        using HttpResponseMessage response = await client.GetAsync(new Uri("/members/me", UriKind.Relative)).ConfigureAwait(false);
        using JsonDocument body = await Body(response).ConfigureAwait(false);
        return body.RootElement.GetProperty("showsFirstName").GetBoolean();
    }

    private static Task<HttpResponseMessage> GetFirstNames(HttpClient client, params Guid[] memberIds)
    {
        string query = string.Join('&', memberIds.Select(id => $"memberId={id}"));
        return client.GetAsync(new Uri($"/members/first-names?{query}", UriKind.Relative));
    }

    private static async Task<JsonDocument> Body(HttpResponseMessage response)
    {
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
    }

    private HttpClient NewAccount()
    {
        return ClientFor(TestTokens.For(TestTokens.NewAccountId()));
    }

    private HttpClient ClientFor(string token)
    {
        HttpClient client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
