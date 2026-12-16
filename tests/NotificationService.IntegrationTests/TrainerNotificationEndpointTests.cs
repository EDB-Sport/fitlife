using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FitLife.Authentication;
using FitLife.Contracts.Testing;
using NotificationService.Clients;

namespace NotificationService.IntegrationTests;

/// <summary>
/// <c>POST /notifications/from-trainer</c> (#1118): a personlig træner sends their own Notifikation to one of their
/// members, or to all their active members. Training says who the trainer's members are; the member's Notifikationslog
/// shows who sent it.
/// </summary>
public sealed class TrainerNotificationEndpointTests
{
    private const string Path = "/notifications/from-trainer";
    private readonly NotificationServiceFactory _factory = new();

    [OneTimeTearDown]
    public async Task Stop()
    {
        await _factory.DisposeAsync().ConfigureAwait(false);
    }

    [Test]
    public async Task Send_WithoutAToken_Returns401()
    {
        // Arrange
        using HttpClient client = _factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.PostAsJsonAsync(new Uri(Path, UriKind.Relative), new { memberId = Guid.NewGuid(), text = "Hej." }).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task Send_AsAMedlem_Returns403()
    {
        // Arrange: staff only, TraenerOrAdmin as every staff action (ACCESS.md); an Admin has no PT-forløb, so no members
        using HttpClient client = ClientWith(TestTokens.For(Guid.NewGuid(), FitLifeRoles.Medlem));

        // Act
        using HttpResponseMessage response = await client.PostAsJsonAsync(new Uri(Path, UriKind.Relative), new { memberId = Guid.NewGuid(), text = "Hej." }).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task Send_ToTheTrainersOwnMember_StoresItAndTheMemberSeesWhoSentIt()
    {
        // Arrange: Anna has a PT-forløb with the trainer, and is a member behind her own account
        var trainer = Guid.NewGuid();
        var anna = Guid.NewGuid();
        var annasAccount = Guid.NewGuid();
        string token = TrainerWith(trainer, new TrainersMember(anna, Active: true));
        _factory.Membership.MemberIds[annasAccount] = anna;
        using HttpClient client = ClientWith(token);

        // Act
        using HttpResponseMessage response = await client.PostAsJsonAsync(new Uri(Path, UriKind.Relative), new { memberId = anna, text = "Husk vand." }).ConfigureAwait(false);

        // Assert: the answer lists the one notification, and Anna's own list shows it with the trainer as sender
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        using HttpClient annasClient = ClientWith(TestTokens.For(annasAccount, FitLifeRoles.Medlem));
        using HttpResponseMessage mine = await annasClient.GetAsync(new Uri("/notifications/mine", UriKind.Relative)).ConfigureAwait(false);
        using var body = JsonDocument.Parse(await mine.Content.ReadAsStringAsync().ConfigureAwait(false));
        JsonElement only = body.RootElement.EnumerateArray().Single();
        Assert.Multiple(() =>
        {
            Assert.That(only.GetProperty("text").GetString(), Is.EqualTo("Husk vand."));
            Assert.That(only.GetProperty("kind").GetString(), Is.EqualTo("TrainerNotification"));
            Assert.That(only.GetProperty("sentBy").GetString(), Is.EqualTo(trainer.ToString()));
        });
    }

    [Test]
    public async Task Send_WithoutAMember_SendsToEachActiveMember()
    {
        // Arrange: two active members and a former one
        var trainer = Guid.NewGuid();
        var anna = Guid.NewGuid();
        var bo = Guid.NewGuid();
        string token = TrainerWith(trainer, new TrainersMember(anna, Active: true), new TrainersMember(bo, Active: true), new TrainersMember(Guid.NewGuid(), Active: false));
        using HttpClient client = ClientWith(token);

        // Act
        using HttpResponseMessage response = await client.PostAsJsonAsync(new Uri(Path, UriKind.Relative), new { text = "Lukket fredag." }).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.That(body.RootElement.EnumerateArray().Select(item => item.GetProperty("memberId").GetString()), Is.EquivalentTo(new[] { anna.ToString(), bo.ToString() }));
    }

    [Test]
    public async Task Send_ToSomeoneWhoIsNotTheTrainersMember_Returns400NotYourMember()
    {
        // Arrange: the trainer has Anna, not the member asked for
        string token = TrainerWith(Guid.NewGuid(), new TrainersMember(Guid.NewGuid(), Active: true));
        using HttpClient client = ClientWith(token);

        // Act
        using HttpResponseMessage response = await client.PostAsJsonAsync(new Uri(Path, UriKind.Relative), new { memberId = Guid.NewGuid(), text = "Hej." }).ConfigureAwait(false);

        // Assert
        Assert.That(await ProblemOf(response).ConfigureAwait(false), Is.EqualTo((HttpStatusCode.BadRequest, "application/problem+json", "NotYourMember")));
    }

    [TestCase("")]
    [TestCase("   ")]
    public async Task Send_WithAnEmptyText_Returns400TextMissing(string text)
    {
        // Arrange
        var anna = Guid.NewGuid();
        using HttpClient client = ClientWith(TrainerWith(Guid.NewGuid(), new TrainersMember(anna, Active: true)));

        // Act
        using HttpResponseMessage response = await client.PostAsJsonAsync(new Uri(Path, UriKind.Relative), new { memberId = anna, text }).ConfigureAwait(false);

        // Assert
        Assert.That(await ProblemOf(response).ConfigureAwait(false), Is.EqualTo((HttpStatusCode.BadRequest, "application/problem+json", "TextMissing")));
    }

    [Test]
    public async Task Send_WithATooLongText_Returns400TextTooLong()
    {
        // Arrange
        var anna = Guid.NewGuid();
        using HttpClient client = ClientWith(TrainerWith(Guid.NewGuid(), new TrainersMember(anna, Active: true)));

        // Act
        using HttpResponseMessage response = await client.PostAsJsonAsync(new Uri(Path, UriKind.Relative), new { memberId = anna, text = new string('a', 501) }).ConfigureAwait(false);

        // Assert
        Assert.That(await ProblemOf(response).ConfigureAwait(false), Is.EqualTo((HttpStatusCode.BadRequest, "application/problem+json", "TextTooLong")));
    }

    [Test]
    public async Task Send_WhenTrainingIsUnavailable_Returns503TrainingUnavailable()
    {
        // Arrange
        string token = TestTokens.For(Guid.NewGuid(), FitLifeRoles.Traener);
        _factory.Training.UnavailableFor.Add(token);
        using HttpClient client = ClientWith(token);

        // Act
        using HttpResponseMessage response = await client.PostAsJsonAsync(new Uri(Path, UriKind.Relative), new { memberId = Guid.NewGuid(), text = "Hej." }).ConfigureAwait(false);

        // Assert
        Assert.That(await ProblemOf(response).ConfigureAwait(false), Is.EqualTo((HttpStatusCode.ServiceUnavailable, "application/problem+json", "TrainingUnavailable")));
    }

    // The status, the media type and the problem details' code
    private static async Task<(HttpStatusCode Status, string? MediaType, string? Code)> ProblemOf(HttpResponseMessage response)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        string? code = null;
        if (body.RootElement.TryGetProperty("code", out JsonElement found))
        {
            code = found.GetString();
        }

        return (response.StatusCode, response.Content.Headers.ContentType?.MediaType, code);
    }

    private string TrainerWith(Guid trainer, params TrainersMember[] members)
    {
        string token = TestTokens.For(trainer, FitLifeRoles.Traener);
        _factory.Training.MembersByToken[token] = members;
        return token;
    }

    private HttpClient ClientWith(string token)
    {
        HttpClient client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
