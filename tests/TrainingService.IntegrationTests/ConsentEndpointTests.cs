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
    public async Task GiveConsent_TwiceToTheSameTrainer_ListsItOnce()
    {
        // Arrange
        (Guid accountId, _) = AMember();
        var trainerId = Guid.NewGuid();
        using HttpClient client = ClientWith(accountId, FitLifeRoles.Medlem);
        using HttpResponseMessage first = await client.PutAsync(ConsentUri(trainerId), content: null).ConfigureAwait(false);

        // Act
        using HttpResponseMessage second = await client.PutAsync(ConsentUri(trainerId), content: null).ConfigureAwait(false);
        using HttpResponseMessage listed = await client.GetAsync(new Uri("/consents/mine", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(second.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(await TrainerIds(listed).ConfigureAwait(false), Is.EqualTo(new[] { trainerId }));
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
        await AssertProblem(response, HttpStatusCode.NotFound, "ConsentNotGiven").ConfigureAwait(false);
    }

    [Test]
    public async Task GiveConsent_AnAccountThatIsNotAMember_Returns404WithTheCode()
    {
        // Arrange: Membership answers 404 for the token's account
        using HttpClient client = ClientWith(Guid.NewGuid(), FitLifeRoles.Medlem);

        // Act
        using HttpResponseMessage response = await client.PutAsync(ConsentUri(Guid.NewGuid()), content: null).ConfigureAwait(false);

        // Assert
        await AssertProblem(response, HttpStatusCode.NotFound, "NotAMember").ConfigureAwait(false);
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
        await AssertProblem(response, HttpStatusCode.ServiceUnavailable, "MembershipUnavailable").ConfigureAwait(false);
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

    internal static async Task AssertProblem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.That(response.StatusCode, Is.EqualTo(status));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.That(body.RootElement.GetProperty("code").GetString(), Is.EqualTo(code));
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
