using System.Net;
using System.Text.Json;

namespace MembershipService.IntegrationTests;

/// <summary>The 409 answers of <c>PUT /members/me/pause</c>, each with its <c>PauseResult</c> code (#1108).</summary>
public sealed partial class PauseApiTests
{
    [Test]
    public async Task Pause_StartingBeforeToday_Returns409WithItsCode()
    {
        // Arrange
        using HttpClient client = await JoinedClient().ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await Pause(client, Iso(Today.AddDays(-1)), Iso(Today.AddDays(30))).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        using JsonDocument body = await Body(response).ConfigureAwait(false);
        Assert.That(body.RootElement.GetProperty("code").GetString(), Is.EqualTo("PauseStartsInThePast"));
    }

    [Test]
    public async Task Pause_StartingThisMonth_Returns409WithItsCode()
    {
        // Arrange
        using HttpClient client = await JoinedClient().ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await Pause(client, Iso(Today), Iso(LastDayOf(NextMonth))).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        using JsonDocument body = await Body(response).ConfigureAwait(false);
        Assert.That(body.RootElement.GetProperty("code").GetString(), Is.EqualTo("PauseStartsThisMonth"));
    }

    [Test]
    public async Task Pause_ForFourWholeMonths_Returns409WithItsCode()
    {
        // Arrange
        using HttpClient client = await JoinedClient().ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await Pause(client, Iso(NextMonth), Iso(LastDayOf(NextMonth.AddMonths(3)))).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        using JsonDocument body = await Body(response).ConfigureAwait(false);
        Assert.That(body.RootElement.GetProperty("code").GetString(), Is.EqualTo("PauseTooLong"));
    }

    [Test]
    public async Task Pause_EndingOnItsStart_Returns409WithItsCode()
    {
        // Arrange
        using HttpClient client = await JoinedClient().ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await Pause(client, Iso(NextMonth), Iso(NextMonth)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        using JsonDocument body = await Body(response).ConfigureAwait(false);
        Assert.That(body.RootElement.GetProperty("code").GetString(), Is.EqualTo("PauseEndsBeforeItStarts"));
    }
}
