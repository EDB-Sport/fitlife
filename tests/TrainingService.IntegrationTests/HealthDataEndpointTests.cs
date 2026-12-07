using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using FitLife.Authentication;

namespace TrainingService.IntegrationTests;

/// <summary>
/// A trainer reads a member's helbredsdata on <c>/members/{memberId}/health-data</c> only with that member's Samtykke to
/// them, each read is logged with who and when, and the member reads that log on <c>/health-data-reads/mine</c> (#1112).
/// The helbredsdata themselves come with #1113.
/// </summary>
public sealed class HealthDataEndpointTests
{
    private readonly TrainingServiceFactory _factory = new();

    [OneTimeTearDown]
    public async Task Stop()
    {
        await _factory.DisposeAsync().ConfigureAwait(false);
    }

    [Test]
    public async Task ReadHealthData_ByTheTrainerWithTheSamtykke_Returns200AndTheMemberSeesTheRead()
    {
        // Arrange: the member gives their Samtykke to the trainer
        (Guid accountId, Guid memberId) = AMember();
        var trainerId = Guid.NewGuid();
        using HttpClient member = ClientWith(accountId, FitLifeRoles.Medlem);
        using HttpClient trainer = ClientWith(trainerId, FitLifeRoles.Traener);
        using HttpResponseMessage given = await member.PutAsync(new Uri($"/consents/mine/{trainerId}", UriKind.Relative), content: null).ConfigureAwait(false);

        // Act
        using HttpResponseMessage read = await trainer.GetAsync(HealthDataUri(memberId)).ConfigureAwait(false);
        using HttpResponseMessage log = await member.GetAsync(new Uri("/health-data-reads/mine", UriKind.Relative)).ConfigureAwait(false);

        // Assert: the answer is the member's, and the member sees who read it
        Assert.That(read.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var answer = JsonDocument.Parse(await read.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.That(answer.RootElement.GetProperty("memberId").GetGuid(), Is.EqualTo(memberId));
        Assert.That(log.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var reads = JsonDocument.Parse(await log.Content.ReadAsStringAsync().ConfigureAwait(false));
        JsonElement[] entries = [.. reads.RootElement.EnumerateArray()];
        Assert.That(entries, Has.Length.EqualTo(1));
        Assert.Multiple(() =>
        {
            Assert.That(entries[0].GetProperty("readBy").GetGuid(), Is.EqualTo(trainerId));
            Assert.That(entries[0].GetProperty("readAt").GetDateTimeOffset(), Is.EqualTo(DateTimeOffset.UtcNow).Within(TimeSpan.FromMinutes(1)));
        });
    }

    [Test]
    public async Task ReadHealthData_WithoutASamtykke_Returns403WithTheCodeAndLogsNothing()
    {
        // Arrange: the member gave their Samtykke to another trainer
        (Guid accountId, Guid memberId) = AMember();
        using HttpClient member = ClientWith(accountId, FitLifeRoles.Medlem);
        using HttpResponseMessage given = await member.PutAsync(new Uri($"/consents/mine/{Guid.NewGuid()}", UriKind.Relative), content: null).ConfigureAwait(false);
        using HttpClient trainer = ClientWith(Guid.NewGuid(), FitLifeRoles.Traener);

        // Act
        using HttpResponseMessage read = await trainer.GetAsync(HealthDataUri(memberId)).ConfigureAwait(false);

        // Assert
        Assert.That(await ConsentEndpointTests.Problem(read).ConfigureAwait(false), Is.EqualTo((HttpStatusCode.Forbidden, "application/problem+json", "ConsentNotGiven")));
        Assert.That(await _factory.Reads.ListForMemberAsync(memberId, CancellationToken.None).ConfigureAwait(false), Is.Empty);
    }

    [Test]
    public async Task ReadHealthData_AfterTheSamtykkeIsWithdrawn_Returns403WithTheCode()
    {
        // Arrange
        (Guid accountId, Guid memberId) = AMember();
        var trainerId = Guid.NewGuid();
        using HttpClient member = ClientWith(accountId, FitLifeRoles.Medlem);
        using HttpClient trainer = ClientWith(trainerId, FitLifeRoles.Traener);
        var consent = new Uri($"/consents/mine/{trainerId}", UriKind.Relative);
        using HttpResponseMessage given = await member.PutAsync(consent, content: null).ConfigureAwait(false);
        using HttpResponseMessage withdrawn = await member.DeleteAsync(consent).ConfigureAwait(false);

        // Act
        using HttpResponseMessage read = await trainer.GetAsync(HealthDataUri(memberId)).ConfigureAwait(false);

        // Assert
        Assert.That(await ConsentEndpointTests.Problem(read).ConfigureAwait(false), Is.EqualTo((HttpStatusCode.Forbidden, "application/problem+json", "ConsentNotGiven")));
    }

    [Test]
    public async Task ReadHealthData_AsAMember_Returns403()
    {
        // Arrange: helbredsdata are read by staff only, and then only with the member's Samtykke
        using HttpClient client = ClientWith(Guid.NewGuid(), FitLifeRoles.Medlem);

        // Act
        using HttpResponseMessage response = await client.GetAsync(HealthDataUri(Guid.NewGuid())).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task ListReads_AnAccountThatIsNotAMember_ReturnsAnEmptyList()
    {
        // Arrange
        using HttpClient client = ClientWith(Guid.NewGuid(), FitLifeRoles.Medlem);

        // Act
        using HttpResponseMessage response = await client.GetAsync(new Uri("/health-data-reads/mine", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await response.Content.ReadAsStringAsync().ConfigureAwait(false), Is.EqualTo("[]"));
    }

    private static Uri HealthDataUri(Guid memberId)
    {
        return new Uri($"/members/{memberId}/health-data", UriKind.Relative);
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
