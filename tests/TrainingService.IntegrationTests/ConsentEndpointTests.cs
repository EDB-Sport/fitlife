using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using FitLife.Authentication;

namespace TrainingService.IntegrationTests;

/// <summary>
/// A member gives and withdraws their Samtykke to one personlig træner on <c>/consents/mine/{trainerId}</c>, and lists the
/// Samtykke they have given (#1112). The route has no member id: the member is the one behind the token's account.
/// </summary>
public sealed class ConsentEndpointTests
{
    private readonly TrainingServiceFactory _factory = new();

    [OneTimeTearDown]
    public async Task Stop()
    {
        await _factory.DisposeAsync().ConfigureAwait(false);
    }

    [Test]
    public async Task GiveConsent_AsAMember_Returns204AndListsIt()
    {
        // Arrange
        (Guid accountId, _) = AMember();
        var trainerId = Guid.NewGuid();
        using HttpClient client = ClientWith(accountId, FitLifeRoles.Medlem);

        // Act
        using HttpResponseMessage given = await client.PutAsync(ConsentUri(trainerId), content: null).ConfigureAwait(false);
        using HttpResponseMessage listed = await client.GetAsync(new Uri("/consents/mine", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(given.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(listed.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await TrainerIds(listed).ConfigureAwait(false), Is.EqualTo(new[] { trainerId }));
    }

    [Test]
    public async Task GiveConsent_TwiceToTheSameTrainer_ListsItOnceAndSavesOnce()
    {
        // Arrange
        (Guid accountId, Guid memberId) = AMember();
        var trainerId = Guid.NewGuid();
        using HttpClient client = ClientWith(accountId, FitLifeRoles.Medlem);
        using HttpResponseMessage first = await client.PutAsync(ConsentUri(trainerId), content: null).ConfigureAwait(false);

        // Act
        using HttpResponseMessage second = await client.PutAsync(ConsentUri(trainerId), content: null).ConfigureAwait(false);
        using HttpResponseMessage listed = await client.GetAsync(new Uri("/consents/mine", UriKind.Relative)).ConfigureAwait(false);

        // Assert: the second changes nothing, so it saves nothing that could undo a withdrawal made at the same time
        Assert.That(second.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(await TrainerIds(listed).ConfigureAwait(false), Is.EqualTo(new[] { trainerId }));
        Assert.That(_factory.Consents.SavesFor(memberId, trainerId), Is.EqualTo(1));
    }

    [Test]
    public async Task WithdrawConsent_AnotherRequestSavedItSinceItWasRead_Returns409WithTheCode()
    {
        // Arrange
        (Guid accountId, Guid memberId) = AMember();
        var trainerId = Guid.NewGuid();
        using HttpClient client = ClientWith(accountId, FitLifeRoles.Medlem);
        using HttpResponseMessage given = await client.PutAsync(ConsentUri(trainerId), content: null).ConfigureAwait(false);
        _factory.Consents.ChangedByAnotherRequest(memberId, trainerId);

        // Act
        using HttpResponseMessage response = await client.DeleteAsync(ConsentUri(trainerId)).ConfigureAwait(false);

        // Assert
        Assert.That(await Problem(response).ConfigureAwait(false), Is.EqualTo((HttpStatusCode.Conflict, "application/problem+json", "ConcurrentChange")));
    }

    [Test]
    public async Task WithdrawConsent_AfterGivingIt_Returns204AndNoLongerListsIt()
    {
        // Arrange
        (Guid accountId, _) = AMember();
        var trainerId = Guid.NewGuid();
        using HttpClient client = ClientWith(accountId, FitLifeRoles.Medlem);
        using HttpResponseMessage given = await client.PutAsync(ConsentUri(trainerId), content: null).ConfigureAwait(false);

        // Act
        using HttpResponseMessage withdrawn = await client.DeleteAsync(ConsentUri(trainerId)).ConfigureAwait(false);
        using HttpResponseMessage listed = await client.GetAsync(new Uri("/consents/mine", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(withdrawn.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(await TrainerIds(listed).ConfigureAwait(false), Is.Empty);
    }

    [Test]
    public async Task WithdrawConsent_NeverGiven_Returns404WithTheCode()
    {
        // Arrange
        (Guid accountId, _) = AMember();
        using HttpClient client = ClientWith(accountId, FitLifeRoles.Medlem);

        // Act
        using HttpResponseMessage response = await client.DeleteAsync(ConsentUri(Guid.NewGuid())).ConfigureAwait(false);

        // Assert
        Assert.That(await Problem(response).ConfigureAwait(false), Is.EqualTo((HttpStatusCode.NotFound, "application/problem+json", "ConsentNotGiven")));
    }

    [Test]
    public async Task GiveConsent_AnAccountThatIsNotAMember_Returns404WithTheCode()
    {
        // Arrange: Membership answers 404 for the token's account
        using HttpClient client = ClientWith(Guid.NewGuid(), FitLifeRoles.Medlem);

        // Act
        using HttpResponseMessage response = await client.PutAsync(ConsentUri(Guid.NewGuid()), content: null).ConfigureAwait(false);

        // Assert
        Assert.That(await Problem(response).ConfigureAwait(false), Is.EqualTo((HttpStatusCode.NotFound, "application/problem+json", "NotAMember")));
    }

    [Test]
    public async Task GiveConsent_WhenMembershipIsUnavailable_Returns503WithTheCode()
    {
        // Arrange
        var accountId = Guid.NewGuid();
        _factory.Membership.UnavailableFor.Add(accountId);
        using HttpClient client = ClientWith(accountId, FitLifeRoles.Medlem);

        // Act
        using HttpResponseMessage response = await client.PutAsync(ConsentUri(Guid.NewGuid()), content: null).ConfigureAwait(false);

        // Assert
        Assert.That(await Problem(response).ConfigureAwait(false), Is.EqualTo((HttpStatusCode.ServiceUnavailable, "application/problem+json", "MembershipUnavailable")));
    }

    [Test]
    public async Task ListConsents_AnAccountThatIsNotAMember_ReturnsAnEmptyList()
    {
        // Arrange
        using HttpClient client = ClientWith(Guid.NewGuid(), FitLifeRoles.Medlem);

        // Act
        using HttpResponseMessage response = await client.GetAsync(new Uri("/consents/mine", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await response.Content.ReadAsStringAsync().ConfigureAwait(false), Is.EqualTo("[]"));
    }

    [Test]
    public async Task GiveConsent_WithOnlyAStaffRole_Returns403()
    {
        // Arrange: a staff-only token is no Medlem
        using HttpClient client = ClientWith(Guid.NewGuid(), FitLifeRoles.Traener);

        // Act
        using HttpResponseMessage response = await client.PutAsync(ConsentUri(Guid.NewGuid()), content: null).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    // The status, the media type and the code of a problem answer
    internal static async Task<(HttpStatusCode Status, string? MediaType, string? Code)> Problem(HttpResponseMessage response)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        string? code = null;
        if (body.RootElement.ValueKind == JsonValueKind.Object && body.RootElement.TryGetProperty("code", out JsonElement found))
        {
            code = found.GetString();
        }

        return (response.StatusCode, response.Content.Headers.ContentType?.MediaType, code);
    }

    private static Uri ConsentUri(Guid trainerId)
    {
        return new Uri($"/consents/mine/{trainerId}", UriKind.Relative);
    }

    private static async Task<Guid[]> TrainerIds(HttpResponseMessage response)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        return [.. body.RootElement.EnumerateArray().Select(consent => consent.GetProperty("trainerId").GetGuid())];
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
