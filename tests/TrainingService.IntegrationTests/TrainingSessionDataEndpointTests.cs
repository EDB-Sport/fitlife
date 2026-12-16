using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FitLife.Authentication;
using TrainingService.Domain;

namespace TrainingService.IntegrationTests;

/// <summary>
/// The Træner writes a træningspas's træningsdata and helbredsdata on <c>/training-programs/{memberId}/sessions/{sessionId}/...</c>
/// (#1113): only on their own PT-forløb, and helbredsdata only while the member's Samtykke to them is given. The helbredsdata
/// are in no trainer's list: a trainer reads them only through the logged read of #1112; the member sees them on their own (#1114).
/// </summary>
public sealed class TrainingSessionDataEndpointTests
{
    private static readonly DateTimeOffset SessionStart = new(2026, 12, 10, 17, 0, 0, TimeSpan.Zero);

    private static readonly object Squats = new
    {
        exercises = new[] { new { name = "Squat", sets = 3, repetitions = 8, load = 60m } },
        notes = "Dybere i bunden næste gang",
    };

    private static readonly object PulseAndWeight = new { pulse = 142, weight = 81.5m };

    private readonly TrainingServiceFactory _factory = new();

    [OneTimeTearDown]
    public async Task Stop()
    {
        await _factory.DisposeAsync().ConfigureAwait(false);
    }

    [Test]
    public async Task WriteTrainingData_AsItsTrainer_Returns204AndTheTrainersListHasIt()
    {
        // Arrange
        var trainerId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        using HttpClient trainer = ClientWith(trainerId, FitLifeRoles.Traener);
        Guid sessionId = await ASessionAsync(trainer, memberId).ConfigureAwait(false);

        // Act
        using HttpResponseMessage written = await trainer.PutAsJsonAsync(TrainingDataUri(memberId, sessionId), Squats).ConfigureAwait(false);
        using HttpResponseMessage listed = await trainer.GetAsync(new Uri("/training-programs", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(written.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        using JsonDocument body = await Json(listed).ConfigureAwait(false);
        JsonElement data = body.RootElement[0].GetProperty("sessions")[0].GetProperty("trainingData");
        Assert.Multiple(() =>
        {
            Assert.That(data.GetProperty("exercises")[0].GetProperty("name").GetString(), Is.EqualTo("Squat"));
            Assert.That(data.GetProperty("exercises")[0].GetProperty("load").GetDecimal(), Is.EqualTo(60m));
            Assert.That(data.GetProperty("notes").GetString(), Is.EqualTo("Dybere i bunden næste gang"));
        });
    }

    [Test]
    public async Task WriteTrainingData_OnAnotherTrainersProgram_Returns404WithTheCode()
    {
        // Arrange
        var memberId = Guid.NewGuid();
        using HttpClient owner = ClientWith(Guid.NewGuid(), FitLifeRoles.Traener);
        using HttpClient other = ClientWith(Guid.NewGuid(), FitLifeRoles.Traener);
        Guid sessionId = await ASessionAsync(owner, memberId).ConfigureAwait(false);

        // Act
        using HttpResponseMessage written = await other.PutAsJsonAsync(TrainingDataUri(memberId, sessionId), Squats).ConfigureAwait(false);

        // Assert
        Assert.That(written.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await Code(written).ConfigureAwait(false), Is.EqualTo("ProgramNotFound"));
    }

    [Test]
    public async Task WriteTrainingData_ForATrainingSessionNotInTheProgram_Returns404WithTheCode()
    {
        // Arrange
        var memberId = Guid.NewGuid();
        using HttpClient trainer = ClientWith(Guid.NewGuid(), FitLifeRoles.Traener);
        await ASessionAsync(trainer, memberId).ConfigureAwait(false);

        // Act
        using HttpResponseMessage written = await trainer.PutAsJsonAsync(TrainingDataUri(memberId, Guid.NewGuid()), Squats).ConfigureAwait(false);

        // Assert
        Assert.That(written.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await Code(written).ConfigureAwait(false), Is.EqualTo("SessionNotFound"));
    }

    [Test]
    public async Task WriteTrainingData_WithAnExerciseWithoutSets_Returns400WithTheCode()
    {
        // Arrange
        var memberId = Guid.NewGuid();
        using HttpClient trainer = ClientWith(Guid.NewGuid(), FitLifeRoles.Traener);
        Guid sessionId = await ASessionAsync(trainer, memberId).ConfigureAwait(false);
        var noSets = new { exercises = new[] { new { name = "Squat", sets = 0, repetitions = 8, load = 60m } } };

        // Act
        using HttpResponseMessage written = await trainer.PutAsJsonAsync(TrainingDataUri(memberId, sessionId), noSets).ConfigureAwait(false);

        // Assert
        Assert.That(written.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await Code(written).ConfigureAwait(false), Is.EqualTo("TrainingDataInvalid"));
    }

    [Test]
    public async Task WriteTrainingData_AsAMember_Returns403()
    {
        // Arrange
        using HttpClient member = ClientWith(Guid.NewGuid(), FitLifeRoles.Medlem);

        // Act
        using HttpResponseMessage written = await member.PutAsJsonAsync(TrainingDataUri(Guid.NewGuid(), Guid.NewGuid()), Squats).ConfigureAwait(false);

        // Assert
        Assert.That(written.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task WriteHealthData_WithTheMembersSamtykke_Returns204AndOnlyTheMembersOwnListShowsIt()
    {
        // Arrange: the trainer's id holds the pulse's digits, so a check of the raw JSON would see them in the id (#1356)
        Guid trainerId = AnIdContaining("142");
        (Guid memberAccountId, Guid memberId) = AMember();
        using HttpClient trainer = ClientWith(trainerId, FitLifeRoles.Traener);
        using HttpClient member = ClientWith(memberAccountId, FitLifeRoles.Medlem);
        Guid sessionId = await ASessionAsync(trainer, memberId).ConfigureAwait(false);
        await _factory.Consents.SaveAsync(Consent.Give(memberId, trainerId, SessionStart), CancellationToken.None).ConfigureAwait(false);

        // Act
        using HttpResponseMessage written = await trainer.PutAsJsonAsync(HealthDataUri(memberId, sessionId), PulseAndWeight).ConfigureAwait(false);
        string trainersList = await trainer.GetStringAsync(new Uri("/training-programs", UriKind.Relative)).ConfigureAwait(false);
        string membersList = await member.GetStringAsync(new Uri("/training-programs/mine", UriKind.Relative)).ConfigureAwait(false);

        // Assert: stored on the træningspas; a trainer reads them only through the logged read (#1112), the member on their own list (#1114).
        // The lists are read by their healthData field, not as text, as the ids are random and may hold the same digits (#1356)
        TrainingProgram stored = await StoredAsync(memberId, trainerId).ConfigureAwait(false);
        using var trainersJson = JsonDocument.Parse(trainersList);
        using var membersJson = JsonDocument.Parse(membersList);
        JsonElement trainersHealthData = HealthDataOf(trainersJson, sessionId);
        JsonElement membersHealthData = HealthDataOf(membersJson, sessionId);
        Assert.Multiple(() =>
        {
            Assert.That(written.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
            Assert.That(stored.Sessions.Single().HealthData, Is.EqualTo(HealthData.Of(142, 81.5m)));
            Assert.That(trainersHealthData.ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(trainersList, Does.Not.Contain("81.5"));
            Assert.That(membersHealthData.ValueKind, Is.EqualTo(JsonValueKind.Object));
        });
        Assert.Multiple(() =>
        {
            Assert.That(membersHealthData.GetProperty("pulse").GetInt32(), Is.EqualTo(142));
            Assert.That(membersHealthData.GetProperty("weight").GetDecimal(), Is.EqualTo(81.5m));
        });
    }

    [Test]
    public async Task WriteHealthData_WithoutTheMembersSamtykke_Returns403WithTheCodeAndStoresNothing()
    {
        // Arrange
        var trainerId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        using HttpClient trainer = ClientWith(trainerId, FitLifeRoles.Traener);
        Guid sessionId = await ASessionAsync(trainer, memberId).ConfigureAwait(false);

        // Act
        using HttpResponseMessage written = await trainer.PutAsJsonAsync(HealthDataUri(memberId, sessionId), PulseAndWeight).ConfigureAwait(false);

        // Assert
        TrainingProgram stored = await StoredAsync(memberId, trainerId).ConfigureAwait(false);
        string? code = await Code(written).ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(written.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That(code, Is.EqualTo("ConsentNotGiven"));
            Assert.That(stored.Sessions.Single().HealthData, Is.Null);
        });
    }

    [Test]
    public async Task WriteHealthData_AfterTheMemberWithdrewTheSamtykke_Returns403WithTheCode()
    {
        // Arrange
        var trainerId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        using HttpClient trainer = ClientWith(trainerId, FitLifeRoles.Traener);
        Guid sessionId = await ASessionAsync(trainer, memberId).ConfigureAwait(false);
        var consent = Consent.Give(memberId, trainerId, SessionStart);
        consent.Withdraw(SessionStart.AddMinutes(5));
        await _factory.Consents.SaveAsync(consent, CancellationToken.None).ConfigureAwait(false);

        // Act
        using HttpResponseMessage written = await trainer.PutAsJsonAsync(HealthDataUri(memberId, sessionId), PulseAndWeight).ConfigureAwait(false);

        // Assert
        Assert.That(written.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(await Code(written).ConfigureAwait(false), Is.EqualTo("ConsentNotGiven"));
    }

    [Test]
    public async Task WriteHealthData_WithoutAValue_Returns400WithTheCode()
    {
        // Arrange
        var trainerId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        using HttpClient trainer = ClientWith(trainerId, FitLifeRoles.Traener);
        Guid sessionId = await ASessionAsync(trainer, memberId).ConfigureAwait(false);
        await _factory.Consents.SaveAsync(Consent.Give(memberId, trainerId, SessionStart), CancellationToken.None).ConfigureAwait(false);

        // Act
        using HttpResponseMessage written = await trainer.PutAsJsonAsync(HealthDataUri(memberId, sessionId), new { }).ConfigureAwait(false);

        // Assert
        Assert.That(written.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await Code(written).ConfigureAwait(false), Is.EqualTo("HealthDataInvalid"));
    }

    private static Uri TrainingDataUri(Guid memberId, Guid sessionId)
    {
        return new Uri($"/training-programs/{memberId}/sessions/{sessionId}/training-data", UriKind.Relative);
    }

    private static Uri HealthDataUri(Guid memberId, Guid sessionId)
    {
        return new Uri($"/training-programs/{memberId}/sessions/{sessionId}/health-data", UriKind.Relative);
    }

    // Starts the trainer's PT-forløb with the member and adds one træningspas; its id
    private static async Task<Guid> ASessionAsync(HttpClient trainer, Guid memberId)
    {
        using HttpResponseMessage started = await trainer.PostAsJsonAsync(new Uri("/training-programs", UriKind.Relative), new { memberId }).ConfigureAwait(false);
        using HttpResponseMessage added = await trainer.PostAsJsonAsync(new Uri($"/training-programs/{memberId}/sessions", UriKind.Relative), new { start = SessionStart })
            .ConfigureAwait(false);
        using JsonDocument body = await Json(added).ConfigureAwait(false);
        return body.RootElement.GetProperty("id").GetGuid();
    }

    private async Task<TrainingProgram> StoredAsync(Guid memberId, Guid trainerId)
    {
        TrainingProgram? stored = await _factory.Programs.FindAsync(memberId, trainerId, CancellationToken.None).ConfigureAwait(false);
        return stored ?? throw new InvalidOperationException("The trainer started the PT-forløb, so it is stored.");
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

    // The healthData field of the træningspas in a list of PT-forløb, as the list answers it
    private static JsonElement HealthDataOf(JsonDocument programs, Guid sessionId)
    {
        JsonElement session = programs.RootElement.EnumerateArray()
            .SelectMany(program => program.GetProperty("sessions").EnumerateArray())
            .Single(candidate => candidate.GetProperty("id").GetGuid() == sessionId);
        return session.GetProperty("healthData");
    }

    // A random id that ends in the given digits, so it shows up in any list that holds it
    private static Guid AnIdContaining(string digits)
    {
        string id = Guid.NewGuid().ToString("N");
        return Guid.ParseExact(id[..^digits.Length] + digits, "N");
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
