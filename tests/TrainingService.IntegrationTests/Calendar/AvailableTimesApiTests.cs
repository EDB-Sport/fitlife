using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FitLife.Authentication;
using TrainingService.Api;
using TrainingService.Domain;

namespace TrainingService.IntegrationTests.Calendar;

/// <summary>A Træner adds, lists and removes their own ledige tider over HTTP (#1110).</summary>
public sealed class AvailableTimesApiTests
{
    private static readonly Uri Times = new("/available-times", UriKind.Relative);
    private static readonly Uri Mine = new("/available-times/mine", UriKind.Relative);
    private static readonly DateTimeOffset Tomorrow = TrainingApiFactory.Now.AddDays(1);
    private static readonly Guid Aarhus = new("11111111-1111-4111-8111-111111111111");

    private static AddAvailableTimeRequest Request(DateTimeOffset start, int minutes = 30)
    {
        return new AddAvailableTimeRequest(start, minutes, Aarhus);
    }

    private static async Task<(HttpStatusCode Status, string? Code)> StatusAndCodeAsync(HttpResponseMessage response)
    {
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        return (response.StatusCode, problem.RootElement.GetProperty("code").GetString());
    }

    private static async Task<AvailableTimeResponse[]> ListAsync(HttpClient client)
    {
        return await client.GetFromJsonAsync<AvailableTimeResponse[]>(Mine).ConfigureAwait(false) ?? [];
    }

    [Test]
    public async Task Post_ByATraener_Returns201AndTheTimeIsListed()
    {
        // Arrange
        using var factory = TrainingApiFactory.New();
        using HttpClient client = factory.ClientOf(Guid.NewGuid());

        // Act
        using HttpResponseMessage response = await client.PostAsJsonAsync(Times, Request(Tomorrow, 45)).ConfigureAwait(false);

        // Assert
        AvailableTimeResponse[] listed = await ListAsync(client).ConfigureAwait(false);
        AvailableTimeResponse? created = await response.Content.ReadFromJsonAsync<AvailableTimeResponse>().ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(created, Is.EqualTo(listed.Single()));
            Assert.That((listed.Single().StartTime, listed.Single().DurationMinutes, listed.Single().CenterId, listed.Single().IsPicked), Is.EqualTo((Tomorrow, 45, Aarhus, false)));
        });
    }

    [Test]
    public async Task Post_ByAnAdmin_Returns201()
    {
        // Arrange
        using var factory = TrainingApiFactory.New();
        using HttpClient client = factory.ClientOf(Guid.NewGuid(), FitLifeRoles.Admin);

        // Act
        using HttpResponseMessage response = await client.PostAsJsonAsync(Times, Request(Tomorrow)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
    }

    [Test]
    public async Task Post_ATimeInThePast_Returns400StartNotInTheFuture()
    {
        // Arrange
        using var factory = TrainingApiFactory.New();
        using HttpClient client = factory.ClientOf(Guid.NewGuid());

        // Act
        using HttpResponseMessage response = await client.PostAsJsonAsync(Times, Request(TrainingApiFactory.Now.AddHours(-1))).ConfigureAwait(false);

        // Assert
        Assert.That(await StatusAndCodeAsync(response).ConfigureAwait(false), Is.EqualTo((HttpStatusCode.BadRequest, "StartNotInTheFuture")));
    }

    [TestCase(0, "DurationUnderOneMinute")]
    [TestCase(241, "DurationOverLimit")]
    public async Task Post_ALengthOutsideTheLimits_Returns400(int minutes, string code)
    {
        // Arrange
        using var factory = TrainingApiFactory.New();
        using HttpClient client = factory.ClientOf(Guid.NewGuid());

        // Act
        using HttpResponseMessage response = await client.PostAsJsonAsync(Times, Request(Tomorrow, minutes)).ConfigureAwait(false);

        // Assert
        Assert.That(await StatusAndCodeAsync(response).ConfigureAwait(false), Is.EqualTo((HttpStatusCode.BadRequest, code)));
    }

    [Test]
    public async Task Post_ATimeThatOverlapsAnother_Returns409OverlapsAnotherTime()
    {
        // Arrange
        using var factory = TrainingApiFactory.New();
        using HttpClient client = factory.ClientOf(Guid.NewGuid());
        using HttpResponseMessage first = await client.PostAsJsonAsync(Times, Request(Tomorrow, 60)).ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await client.PostAsJsonAsync(Times, Request(Tomorrow.AddMinutes(30))).ConfigureAwait(false);

        // Assert
        (HttpStatusCode, string?) problem = await StatusAndCodeAsync(response).ConfigureAwait(false);
        AvailableTimeResponse[] listed = await ListAsync(client).ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(problem, Is.EqualTo((HttpStatusCode.Conflict, "OverlapsAnotherTime")));
            Assert.That(listed, Has.Length.EqualTo(1));
        });
    }

    [Test]
    public async Task Post_TheSameTimeForAnotherTraener_Returns201()
    {
        // Arrange
        using var factory = TrainingApiFactory.New();
        using HttpClient louise = factory.ClientOf(Guid.NewGuid());
        using HttpClient mette = factory.ClientOf(Guid.NewGuid());
        using HttpResponseMessage first = await louise.PostAsJsonAsync(Times, Request(Tomorrow)).ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await mette.PostAsJsonAsync(Times, Request(Tomorrow)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
    }

    [Test]
    public async Task GetMine_GivesOnlyTheTraenersOwnUpcomingTimesByStart()
    {
        // Arrange
        using var factory = TrainingApiFactory.New();
        var louise = Guid.NewGuid();
        var mette = Guid.NewGuid();
        await factory.SaveAsync(new TrainerCalendar(louise.ToString(),
        [
            new AvailableTime(Guid.NewGuid(), Tomorrow.AddDays(1), TimeSpan.FromMinutes(30), Aarhus),
            new AvailableTime(Guid.NewGuid(), Tomorrow, TimeSpan.FromMinutes(30), Aarhus),
            new AvailableTime(Guid.NewGuid(), TrainingApiFactory.Now.AddHours(-2), TimeSpan.FromMinutes(30), Aarhus),
        ])).ConfigureAwait(false);
        await factory.SaveAsync(new TrainerCalendar(mette.ToString(), [new AvailableTime(Guid.NewGuid(), Tomorrow, TimeSpan.FromMinutes(30), Aarhus)])).ConfigureAwait(false);
        using HttpClient client = factory.ClientOf(louise);

        // Act
        AvailableTimeResponse[] listed = await ListAsync(client).ConfigureAwait(false);

        // Assert
        Assert.That(listed.Select(time => time.StartTime), Is.EqualTo(new[] { Tomorrow, Tomorrow.AddDays(1) }));
    }

    [Test]
    public async Task GetMine_WithoutAnyTime_ReturnsAnEmptyList()
    {
        // Arrange
        using var factory = TrainingApiFactory.New();
        using HttpClient client = factory.ClientOf(Guid.NewGuid());

        // Act
        using HttpResponseMessage response = await client.GetAsync(Mine).ConfigureAwait(false);

        // Assert
        string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        Assert.That((response.StatusCode, body), Is.EqualTo((HttpStatusCode.OK, "[]")));
    }

    [Test]
    public async Task Delete_ATimeNobodyHasPicked_Returns204AndItIsGone()
    {
        // Arrange
        using var factory = TrainingApiFactory.New();
        using HttpClient client = factory.ClientOf(Guid.NewGuid());
        using HttpResponseMessage added = await client.PostAsJsonAsync(Times, Request(Tomorrow)).ConfigureAwait(false);
        AvailableTimeResponse[] listedBefore = await ListAsync(client).ConfigureAwait(false);
        AvailableTimeResponse created = listedBefore.Single();

        // Act
        using HttpResponseMessage response = await client.DeleteAsync(new Uri($"/available-times/{created.Id}", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        AvailableTimeResponse[] listed = await ListAsync(client).ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(added.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
            Assert.That(listed, Is.Empty);
        });
    }

    [Test]
    public async Task Delete_ATimeAMemberHasPicked_Returns409TimePickedAndItStays()
    {
        // Arrange
        using var factory = TrainingApiFactory.New();
        var louise = Guid.NewGuid();
        var picked = new AvailableTime(Guid.NewGuid(), Tomorrow, TimeSpan.FromMinutes(30), Aarhus, pickedBy: Guid.NewGuid());
        await factory.SaveAsync(new TrainerCalendar(louise.ToString(), [picked])).ConfigureAwait(false);
        using HttpClient client = factory.ClientOf(louise);

        // Act
        using HttpResponseMessage response = await client.DeleteAsync(new Uri($"/available-times/{picked.Id}", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        (HttpStatusCode, string?) problem = await StatusAndCodeAsync(response).ConfigureAwait(false);
        AvailableTimeResponse[] listed = await ListAsync(client).ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(problem, Is.EqualTo((HttpStatusCode.Conflict, "TimePicked")));
            Assert.That(listed.Single().IsPicked, Is.True);
        });
    }

    [Test]
    public async Task Delete_ATimeInAnotherTraenersCalendar_Returns404TimeNotFound()
    {
        // Arrange
        using var factory = TrainingApiFactory.New();
        var mette = Guid.NewGuid();
        var theirs = new AvailableTime(Guid.NewGuid(), Tomorrow, TimeSpan.FromMinutes(30), Aarhus);
        await factory.SaveAsync(new TrainerCalendar(mette.ToString(), [theirs])).ConfigureAwait(false);
        using HttpClient client = factory.ClientOf(Guid.NewGuid());

        // Act
        using HttpResponseMessage response = await client.DeleteAsync(new Uri($"/available-times/{theirs.Id}", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        (HttpStatusCode, string?) problem = await StatusAndCodeAsync(response).ConfigureAwait(false);
        TrainerCalendar? theirCalendar = await factory.FindAsync(mette).ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(problem, Is.EqualTo((HttpStatusCode.NotFound, "TimeNotFound")));
            Assert.That(theirCalendar?.Times, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task Post_WhenAnotherRequestSavedFirst_Returns409ConcurrentChange()
    {
        // Arrange
        using var factory = TrainingApiFactory.New();
        var louise = Guid.NewGuid();
        using HttpClient client = factory.ClientOf(louise);
        using HttpResponseMessage first = await client.PostAsJsonAsync(Times, Request(Tomorrow)).ConfigureAwait(false);
        using TrainingApiFactory stale = factory.WithEverySaveStale();
        using HttpClient staleClient = stale.ClientOf(louise);

        // Act
        using HttpResponseMessage response = await staleClient.PostAsJsonAsync(Times, Request(Tomorrow.AddDays(1))).ConfigureAwait(false);

        // Assert
        Assert.That(await StatusAndCodeAsync(response).ConfigureAwait(false), Is.EqualTo((HttpStatusCode.Conflict, "ConcurrentChange")));
    }

    [Test]
    public async Task EveryEndpoint_ForAMedlem_Returns403()
    {
        // Arrange
        using var factory = TrainingApiFactory.New();
        using HttpClient client = factory.ClientOf(Guid.NewGuid(), FitLifeRoles.Medlem);

        // Act
        HttpStatusCode[] statuses =
        [
            (await client.PostAsJsonAsync(Times, Request(Tomorrow)).ConfigureAwait(false)).StatusCode,
            (await client.GetAsync(Mine).ConfigureAwait(false)).StatusCode,
            (await client.DeleteAsync(new Uri($"/available-times/{Guid.NewGuid()}", UriKind.Relative)).ConfigureAwait(false)).StatusCode,
        ];

        // Assert
        Assert.That(statuses, Is.EqualTo(new[] { HttpStatusCode.Forbidden, HttpStatusCode.Forbidden, HttpStatusCode.Forbidden }));
    }

    [Test]
    public async Task EveryEndpoint_WithoutAToken_Returns401()
    {
        // Arrange
        using var factory = TrainingApiFactory.New();
        using HttpClient client = factory.CreateClient();

        // Act
        HttpStatusCode[] statuses =
        [
            (await client.PostAsJsonAsync(Times, Request(Tomorrow)).ConfigureAwait(false)).StatusCode,
            (await client.GetAsync(Mine).ConfigureAwait(false)).StatusCode,
            (await client.DeleteAsync(new Uri($"/available-times/{Guid.NewGuid()}", UriKind.Relative)).ConfigureAwait(false)).StatusCode,
        ];

        // Assert
        Assert.That(statuses, Is.EqualTo(new[] { HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized }));
    }
}
