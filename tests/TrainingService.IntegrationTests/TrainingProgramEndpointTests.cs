using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FitLife.Authentication;

namespace TrainingService.IntegrationTests;

/// <summary>
/// A Træner starts a PT-forløb with a member on <c>/training-programs</c> and adds træningspas to it, and the member reads
/// their own on <c>/training-programs/mine</c> (#1331). The trainer is always the token's account.
/// </summary>
public sealed class TrainingProgramEndpointTests
{
    private static readonly DateTimeOffset SessionStart = new(2026, 12, 10, 17, 0, 0, TimeSpan.Zero);

    private readonly TrainingServiceFactory _factory = new();

    [OneTimeTearDown]
    public async Task Stop()
    {
        await _factory.DisposeAsync().ConfigureAwait(false);
    }

    [Test]
    public async Task Start_AsATraener_Returns201AndListsItForTheTrainer()
    {
        // Arrange
        var memberId = Guid.NewGuid();
        using HttpClient trainer = ClientWith(Guid.NewGuid(), FitLifeRoles.Traener);

        // Act
        using HttpResponseMessage started = await Start(trainer, memberId).ConfigureAwait(false);
        using HttpResponseMessage listed = await trainer.GetAsync(ProgramsUri).ConfigureAwait(false);

        // Assert
        Assert.That(started.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        Assert.That(listed.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await MemberIds(listed).ConfigureAwait(false), Is.EqualTo(new[] { memberId }));
    }

    [Test]
    public async Task Start_TwiceWithTheSameMember_Returns409WithTheCode()
    {
        // Arrange
        var memberId = Guid.NewGuid();
        using HttpClient trainer = ClientWith(Guid.NewGuid(), FitLifeRoles.Traener);
        using HttpResponseMessage first = await Start(trainer, memberId).ConfigureAwait(false);

        // Act
        using HttpResponseMessage second = await Start(trainer, memberId).ConfigureAwait(false);

        // Assert
        Assert.That(second.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(await Code(second).ConfigureAwait(false), Is.EqualTo("ProgramAlreadyStarted"));
    }

    [Test]
    public async Task Start_WithTheSameMemberByAnotherTrainer_Returns201()
    {
        // Arrange: one PT-forløb per member and trainer, so another trainer may start their own
        var memberId = Guid.NewGuid();
        using HttpClient firstTrainer = ClientWith(Guid.NewGuid(), FitLifeRoles.Traener);
        using HttpClient secondTrainer = ClientWith(Guid.NewGuid(), FitLifeRoles.Traener);
        using HttpResponseMessage first = await Start(firstTrainer, memberId).ConfigureAwait(false);

        // Act
        using HttpResponseMessage second = await Start(secondTrainer, memberId).ConfigureAwait(false);

        // Assert
        Assert.That(second.StatusCode, Is.EqualTo(HttpStatusCode.Created));
    }

    [Test]
    public async Task Start_WithoutAMember_Returns400WithTheCode()
    {
        // Arrange
        using HttpClient trainer = ClientWith(Guid.NewGuid(), FitLifeRoles.Traener);

        // Act
        using HttpResponseMessage started = await Start(trainer, Guid.Empty).ConfigureAwait(false);

        // Assert
        Assert.That(started.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await Code(started).ConfigureAwait(false), Is.EqualTo("MemberIdMissing"));
    }

    [Test]
    public async Task Start_AsAMedlem_Returns403()
    {
        // Arrange
        using HttpClient member = ClientWith(Guid.NewGuid(), FitLifeRoles.Medlem);

        // Act
        using HttpResponseMessage started = await Start(member, Guid.NewGuid()).ConfigureAwait(false);

        // Assert
        Assert.That(started.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task List_AsATraener_ListsOnlyTheirOwn()
    {
        // Arrange
        var mine = Guid.NewGuid();
        using HttpClient trainer = ClientWith(Guid.NewGuid(), FitLifeRoles.Traener);
        using HttpClient otherTrainer = ClientWith(Guid.NewGuid(), FitLifeRoles.Traener);
        using HttpResponseMessage started = await Start(trainer, mine).ConfigureAwait(false);
        using HttpResponseMessage othersStarted = await Start(otherTrainer, Guid.NewGuid()).ConfigureAwait(false);

        // Act
        using HttpResponseMessage listed = await trainer.GetAsync(ProgramsUri).ConfigureAwait(false);

        // Assert
        Assert.That(await MemberIds(listed).ConfigureAwait(false), Is.EqualTo(new[] { mine }));
    }

    [Test]
    public async Task AddSession_ToTheirOwnProgram_Returns201AndTheMemberSeesIt()
    {
        // Arrange
        (Guid memberAccountId, Guid memberId) = AMember();
        var trainerId = Guid.NewGuid();
        using HttpClient trainer = ClientWith(trainerId, FitLifeRoles.Traener);
        using HttpClient member = ClientWith(memberAccountId, FitLifeRoles.Medlem);
        using HttpResponseMessage started = await Start(trainer, memberId).ConfigureAwait(false);

        // Act
        using HttpResponseMessage added = await AddSession(trainer, memberId).ConfigureAwait(false);
        using HttpResponseMessage mine = await member.GetAsync(MineUri).ConfigureAwait(false);

        // Assert
        Assert.That(added.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        Assert.That(mine.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using JsonDocument body = await Json(mine).ConfigureAwait(false);
        JsonElement program = body.RootElement.EnumerateArray().Single();
        Assert.Multiple(() =>
        {
            Assert.That(program.GetProperty("trainerId").GetGuid(), Is.EqualTo(trainerId));
            Assert.That(program.GetProperty("sessions").EnumerateArray().Select(session => session.GetProperty("start").GetDateTimeOffset()), Is.EqualTo(new[] { SessionStart }));
        });
    }

    [Test]
    public async Task AddSession_WithoutAProgramWithThatMember_Returns404WithTheCode()
    {
        // Arrange: another trainer's PT-forløb with the member is not this trainer's
        var memberId = Guid.NewGuid();
        using HttpClient otherTrainer = ClientWith(Guid.NewGuid(), FitLifeRoles.Traener);
        using HttpClient trainer = ClientWith(Guid.NewGuid(), FitLifeRoles.Traener);
        using HttpResponseMessage othersStarted = await Start(otherTrainer, memberId).ConfigureAwait(false);

        // Act
        using HttpResponseMessage added = await AddSession(trainer, memberId).ConfigureAwait(false);

        // Assert
        Assert.That(added.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await Code(added).ConfigureAwait(false), Is.EqualTo("ProgramNotFound"));
    }

    [Test]
    public async Task AddSession_WithoutAStart_Returns400WithTheCodeAndAddsNothing()
    {
        // Arrange
        (Guid memberAccountId, Guid memberId) = AMember();
        using HttpClient trainer = ClientWith(Guid.NewGuid(), FitLifeRoles.Traener);
        using HttpClient member = ClientWith(memberAccountId, FitLifeRoles.Medlem);
        using HttpResponseMessage started = await Start(trainer, memberId).ConfigureAwait(false);

        // Act
        using HttpResponseMessage added = await trainer.PostAsJsonAsync(new Uri($"/training-programs/{memberId}/sessions", UriKind.Relative), new { }).ConfigureAwait(false);
        using HttpResponseMessage mine = await member.GetAsync(MineUri).ConfigureAwait(false);

        // Assert
        Assert.That(added.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await Code(added).ConfigureAwait(false), Is.EqualTo("SessionStartMissing"));
        using JsonDocument body = await Json(mine).ConfigureAwait(false);
        Assert.That(body.RootElement.EnumerateArray().Single().GetProperty("sessions").GetArrayLength(), Is.Zero);
    }

    [Test]
    public async Task Mine_ForAnAccountThatIsNotAMember_IsEmpty()
    {
        // Arrange
        using HttpClient member = ClientWith(Guid.NewGuid(), FitLifeRoles.Medlem);

        // Act
        using HttpResponseMessage mine = await member.GetAsync(MineUri).ConfigureAwait(false);

        // Assert
        Assert.That(mine.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await MemberIds(mine).ConfigureAwait(false), Is.Empty);
    }

    [Test]
    public async Task Mine_WhenMembershipIsUnavailable_Returns503WithTheCode()
    {
        // Arrange
        var accountId = Guid.NewGuid();
        _factory.Membership.UnavailableFor.Add(accountId);
        using HttpClient member = ClientWith(accountId, FitLifeRoles.Medlem);

        // Act
        using HttpResponseMessage mine = await member.GetAsync(MineUri).ConfigureAwait(false);

        // Assert
        Assert.That(mine.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
        Assert.That(await Code(mine).ConfigureAwait(false), Is.EqualTo("MembershipUnavailable"));
    }

    private static Uri ProgramsUri => new("/training-programs", UriKind.Relative);

    private static Uri MineUri => new("/training-programs/mine", UriKind.Relative);

    private static Task<HttpResponseMessage> Start(HttpClient client, Guid memberId)
    {
        return client.PostAsJsonAsync(ProgramsUri, new { memberId });
    }

    private static Task<HttpResponseMessage> AddSession(HttpClient client, Guid memberId)
    {
        return client.PostAsJsonAsync(new Uri($"/training-programs/{memberId}/sessions", UriKind.Relative), new { start = SessionStart });
    }

    private static async Task<JsonDocument> Json(HttpResponseMessage response)
    {
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
    }

    private static async Task<Guid[]> MemberIds(HttpResponseMessage response)
    {
        using JsonDocument body = await Json(response).ConfigureAwait(false);
        return [.. body.RootElement.EnumerateArray().Select(program => program.GetProperty("memberId").GetGuid())];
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
