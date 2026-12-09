using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FitLife.Authentication;
using TrainingService.Domain;

namespace TrainingService.IntegrationTests;

/// <summary>
/// A member sees the træningsdata and helbredsdata their personlige træner wrote, on <c>GET /training-programs/mine</c>, and
/// exports all of it as a JSON file on <c>GET /training-programs/mine/export</c>, a read that is logged as in #1112 (#1114).
/// A member sees only their own.
/// </summary>
public sealed class MyTrainingDataEndpointTests
{
    private static readonly DateTimeOffset SessionStart = new(2026, 12, 10, 17, 0, 0, TimeSpan.Zero);

    private static readonly object Squats = new
    {
        exercises = new[] { new { name = "Squat", sets = 3, repetitions = 8, load = 60m } },
        notes = "Dybere i bunden næste gang",
    };

    private static readonly object PulseAndWeight = new { pulse = 142, weight = 81.5m };

    private static readonly Uri Mine = new("/training-programs/mine", UriKind.Relative);

    private static readonly Uri Export = new("/training-programs/mine/export", UriKind.Relative);

    private readonly TrainingServiceFactory _factory = new();

    [OneTimeTearDown]
    public async Task Stop()
    {
        await _factory.DisposeAsync().ConfigureAwait(false);
    }

    [Test]
    public async Task ListMine_AfterTheTrainerWroteBoth_ShowsTheTrainingDataAndHealthDataOnTheTrainingSession()
    {
        // Arrange
        (Guid accountId, Guid memberId) = AMember();
        using HttpClient member = ClientWith(accountId, FitLifeRoles.Medlem);
        await ASessionWithDataAsync(Guid.NewGuid(), memberId).ConfigureAwait(false);

        // Act
        using HttpResponseMessage listed = await member.GetAsync(Mine).ConfigureAwait(false);

        // Assert
        using JsonDocument body = await Json(listed).ConfigureAwait(false);
        JsonElement session = body.RootElement[0].GetProperty("sessions")[0];
        Assert.Multiple(() =>
        {
            Assert.That(session.GetProperty("trainingData").GetProperty("exercises")[0].GetProperty("name").GetString(), Is.EqualTo("Squat"));
            Assert.That(session.GetProperty("healthData").GetProperty("pulse").GetInt32(), Is.EqualTo(142));
            Assert.That(session.GetProperty("healthData").GetProperty("weight").GetDecimal(), Is.EqualTo(81.5m));
        });
    }

    [Test]
    public async Task ListMine_ShowsOnlyTheMembersOwnData()
    {
        // Arrange
        (Guid accountId, _) = AMember();
        (_, Guid otherMemberId) = AMember();
        using HttpClient member = ClientWith(accountId, FitLifeRoles.Medlem);
        await ASessionWithDataAsync(Guid.NewGuid(), otherMemberId).ConfigureAwait(false);

        // Act
        string listed = await member.GetStringAsync(Mine).ConfigureAwait(false);

        // Assert
        Assert.That(listed, Is.EqualTo("[]"));
    }

    [Test]
    public async Task Export_AsTheMember_IsAJsonFileWithAllTheirTrainingDataAndHealthData()
    {
        // Arrange
        (Guid accountId, Guid memberId) = AMember();
        using HttpClient member = ClientWith(accountId, FitLifeRoles.Medlem);
        await ASessionWithDataAsync(Guid.NewGuid(), memberId).ConfigureAwait(false);
        await ASessionWithDataAsync(Guid.NewGuid(), memberId).ConfigureAwait(false);

        // Act
        using HttpResponseMessage exported = await member.GetAsync(Export).ConfigureAwait(false);

        // Assert
        using JsonDocument body = await Json(exported).ConfigureAwait(false);
        JsonElement programs = body.RootElement.GetProperty("trainingPrograms");
        Assert.Multiple(() =>
        {
            Assert.That(exported.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(exported.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/json"));
            Assert.That(exported.Content.Headers.ContentDisposition?.DispositionType, Is.EqualTo("attachment"));
            Assert.That(exported.Content.Headers.ContentDisposition?.FileName, Is.EqualTo("fitlife-traeningsdata.json"));
            Assert.That(body.RootElement.GetProperty("memberId").GetGuid(), Is.EqualTo(memberId));
            Assert.That(programs.GetArrayLength(), Is.EqualTo(2), "a PT-forløb with each trainer");
            Assert.That(programs[1].GetProperty("sessions")[0].GetProperty("trainingData").GetProperty("notes").GetString(), Is.EqualTo("Dybere i bunden næste gang"));
            Assert.That(programs[1].GetProperty("sessions")[0].GetProperty("healthData").GetProperty("pulse").GetInt32(), Is.EqualTo(142));
        });
    }

    [Test]
    public async Task Export_IsLoggedAsAReadOfTheMembersHealthDataByThemselves()
    {
        // Arrange
        (Guid accountId, Guid memberId) = AMember();
        using HttpClient member = ClientWith(accountId, FitLifeRoles.Medlem);

        // Act
        using HttpResponseMessage exported = await member.GetAsync(Export).ConfigureAwait(false);

        // Assert
        IReadOnlyList<HealthDataRead> reads = await _factory.Reads.ListForMemberAsync(memberId, CancellationToken.None).ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(exported.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(reads.Select(read => (read.MemberId, read.ReadBy)), Is.EqualTo(new[] { (memberId, accountId) }));
        });
    }

    [Test]
    public async Task Export_HoldsNoOtherMembersData()
    {
        // Arrange
        (Guid accountId, Guid memberId) = AMember();
        (_, Guid otherMemberId) = AMember();
        using HttpClient member = ClientWith(accountId, FitLifeRoles.Medlem);
        await ASessionWithDataAsync(Guid.NewGuid(), otherMemberId).ConfigureAwait(false);

        // Act
        using HttpResponseMessage exported = await member.GetAsync(Export).ConfigureAwait(false);

        // Assert
        using JsonDocument body = await Json(exported).ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(body.RootElement.GetProperty("memberId").GetGuid(), Is.EqualTo(memberId));
            Assert.That(body.RootElement.GetProperty("trainingPrograms").GetArrayLength(), Is.Zero);
        });
    }

    [Test]
    public async Task Export_ForAnAccountThatIsNotAMember_Returns404WithTheCode()
    {
        // Arrange
        using HttpClient member = ClientWith(Guid.NewGuid(), FitLifeRoles.Medlem);

        // Act
        using HttpResponseMessage exported = await member.GetAsync(Export).ConfigureAwait(false);

        // Assert
        Assert.That(exported.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await Code(exported).ConfigureAwait(false), Is.EqualTo("NotAMember"));
    }

    [Test]
    public async Task Export_WhenMembershipIsUnavailable_Returns503WithTheCode()
    {
        // Arrange
        var accountId = Guid.NewGuid();
        _factory.Membership.UnavailableFor.Add(accountId);
        using HttpClient member = ClientWith(accountId, FitLifeRoles.Medlem);

        // Act
        using HttpResponseMessage exported = await member.GetAsync(Export).ConfigureAwait(false);

        // Assert
        Assert.That(exported.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
        Assert.That(await Code(exported).ConfigureAwait(false), Is.EqualTo("MembershipUnavailable"));
    }

    [Test]
    public async Task Export_AsATrainer_Returns403()
    {
        // Arrange
        using HttpClient trainer = ClientWith(Guid.NewGuid(), FitLifeRoles.Traener);

        // Act
        using HttpResponseMessage exported = await trainer.GetAsync(Export).ConfigureAwait(false);

        // Assert
        Assert.That(exported.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    // The trainer starts a PT-forløb with the member, adds a træningspas and writes its træningsdata and, with the member's Samtykke, its helbredsdata
    private async Task ASessionWithDataAsync(Guid trainerId, Guid memberId)
    {
        using HttpClient trainer = ClientWith(trainerId, FitLifeRoles.Traener);
        await _factory.Consents.SaveAsync(Consent.Give(memberId, trainerId, SessionStart), CancellationToken.None).ConfigureAwait(false);
        using HttpResponseMessage started = await trainer.PostAsJsonAsync(new Uri("/training-programs", UriKind.Relative), new { memberId }).ConfigureAwait(false);
        using HttpResponseMessage added = await trainer.PostAsJsonAsync(new Uri($"/training-programs/{memberId}/sessions", UriKind.Relative), new { start = SessionStart })
            .ConfigureAwait(false);
        using JsonDocument session = await Json(added).ConfigureAwait(false);
        string sessionPath = $"/training-programs/{memberId}/sessions/{session.RootElement.GetProperty("id").GetGuid()}";
        using HttpResponseMessage training = await trainer.PutAsJsonAsync(new Uri($"{sessionPath}/training-data", UriKind.Relative), Squats).ConfigureAwait(false);
        using HttpResponseMessage health = await trainer.PutAsJsonAsync(new Uri($"{sessionPath}/health-data", UriKind.Relative), PulseAndWeight).ConfigureAwait(false);
        Assert.That((training.StatusCode, health.StatusCode), Is.EqualTo((HttpStatusCode.NoContent, HttpStatusCode.NoContent)), "the trainer wrote both");
    }

    private static async Task<JsonDocument> Json(HttpResponseMessage response)
    {
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
    }

    private static async Task<string?> Code(HttpResponseMessage response)
    {
        using JsonDocument body = await Json(response).ConfigureAwait(false);
        return body.RootElement.GetProperty("code").GetString();
    }

    private (Guid AccountId, Guid MemberId) AMember()
    {
        var accountId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        _factory.Membership.MemberIds[accountId] = memberId;
        return (accountId, memberId);
    }

    private HttpClient ClientWith(Guid accountId, string role)
    {
        HttpClient client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestTokens.For(accountId, role));
        return client;
    }
}
