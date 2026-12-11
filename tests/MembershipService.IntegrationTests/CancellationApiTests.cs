using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using FitLife.Health;
using MembershipService.Domain;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace MembershipService.IntegrationTests;

/// <summary>
/// <c>POST /members/me/cancellation</c> (UC8, #249): one call, no body, and what <c>GET /members/me</c> shows afterwards.
/// The clock stands still at a fixed moment in the real month, so the last training day is known; the test tokens stay valid.
/// </summary>
public sealed class CancellationApiTests
{
    private static readonly Uri CancellationUri = new("/members/me/cancellation", UriKind.Relative);

    private readonly MongoDbFixture _mongo;
    private readonly MembershipFactory _factory;
    private readonly FakeTimeProvider _clock = new(TimeProvider.System.GetUtcNow());
    private WebApplicationFactory<Program>? _app;

    public CancellationApiTests()
    {
        _mongo = new MongoDbFixture();
        _factory = new MembershipFactory(_mongo);
    }

    private DateOnly Today => DanishDate.Today(_clock); // Membership's today is the Danish date (#1295)

    // The last day of the month after today's month
    private DateOnly LastTrainingDay => new DateOnly(Today.Year, Today.Month, 1).AddMonths(2).AddDays(-1);

    private WebApplicationFactory<Program> App => _app ?? throw new InvalidOperationException("MongoDB isn't started");

    [OneTimeSetUp]
    public async Task StartMongoDb()
    {
        await _mongo.StartAsync().ConfigureAwait(false);
        _app = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(_clock)));
    }

    [OneTimeTearDown]
    public async Task Stop()
    {
        if (_app is not null)
        {
            await _app.DisposeAsync().ConfigureAwait(false);
        }

        await _factory.DisposeAsync().ConfigureAwait(false);
        await _mongo.DisposeAsync().ConfigureAwait(false);
    }

    [Test]
    public async Task Cancel_WhenActive_Returns200WithTheLastTrainingDay()
    {
        // Arrange
        using HttpClient client = await JoinedClient().ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await client.PostAsync(CancellationUri, content: null).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using JsonDocument body = await Body(response).ConfigureAwait(false);
        Assert.That(body.RootElement.GetProperty("lastTrainingDay").GetString(), Is.EqualTo(Iso(LastTrainingDay)));
    }

    [Test]
    public async Task GetMine_AfterCancelling_ShowsTheStatusAndTheLastTrainingDay()
    {
        // Arrange
        using HttpClient client = await JoinedClient().ConfigureAwait(false);
        using HttpResponseMessage cancelled = await client.PostAsync(CancellationUri, content: null).ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await client.GetAsync(new Uri("/members/me", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(cancelled.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using JsonDocument body = await Body(response).ConfigureAwait(false);
        Assert.That(body.RootElement.GetProperty("membershipStatus").GetString(), Is.EqualTo("Cancelled"));
        // Opsagt keeps the right to book until the membership ends (#913, #203)
        Assert.That(body.RootElement.GetProperty("isActive").GetBoolean(), Is.True);
        Assert.That(body.RootElement.GetProperty("lastTrainingDay").GetString(), Is.EqualTo(Iso(LastTrainingDay)));
    }

    [Test]
    public async Task GetByAccount_AfterCancelling_MayStillBook()
    {
        // Arrange: Booking asks this lookup before each reservation (#913)
        string accountId = TestTokens.NewAccountId();
        using HttpClient client = ClientFor(TestTokens.For(accountId));
        using HttpResponseMessage joined = await client.PostAsync(new Uri("/members", UriKind.Relative), content: null).ConfigureAwait(false);
        using HttpResponseMessage cancelled = await client.PostAsync(CancellationUri, content: null).ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await client.GetAsync(new Uri($"/members/by-account/{accountId}", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        using JsonDocument body = await Body(response).ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That((joined.StatusCode, cancelled.StatusCode), Is.EqualTo((HttpStatusCode.Created, HttpStatusCode.OK)));
            Assert.That(body.RootElement.GetProperty("membershipStatus").GetString(), Is.EqualTo("Cancelled"));
            Assert.That(body.RootElement.GetProperty("isActive").GetBoolean(), Is.True);
        });
    }

    [Test]
    public async Task Cancel_WhenAlreadyCancelled_Returns409MembershipAlreadyCancelled()
    {
        // Arrange
        using HttpClient client = await JoinedClient().ConfigureAwait(false);
        using HttpResponseMessage first = await client.PostAsync(CancellationUri, content: null).ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await client.PostAsync(CancellationUri, content: null).ConfigureAwait(false);

        // Assert
        Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        using JsonDocument body = await Body(response).ConfigureAwait(false);
        Assert.That(body.RootElement.GetProperty("code").GetString(), Is.EqualTo("MembershipAlreadyCancelled"));
    }

    [Test]
    public async Task Cancel_WhenTheAccountHasNotJoined_Returns404()
    {
        // Arrange
        using HttpClient client = ClientFor(TestTokens.For(TestTokens.NewAccountId()));

        // Act
        using HttpResponseMessage response = await client.PostAsync(CancellationUri, content: null).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task Cancel_WithoutAToken_Returns401()
    {
        // Arrange
        using HttpClient client = App.CreateClient();

        // Act
        using HttpResponseMessage response = await client.PostAsync(CancellationUri, content: null).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task Join_AfterTheMembershipEnded_AnswersTheNewMembershipForTheSameMember()
    {
        // Arrange (#1041): cancelled, and the day after the last training day the membership is Afsluttet
        Uri mine = new("/members/me", UriKind.Relative);
        using HttpClient client = await JoinedClient().ConfigureAwait(false);
        using HttpResponseMessage before = await client.GetAsync(mine).ConfigureAwait(false);
        using JsonDocument first = await Body(before).ConfigureAwait(false);
        using HttpResponseMessage cancelled = await client.PostAsync(CancellationUri, content: null).ConfigureAwait(false);
        _clock.Advance(TimeSpan.FromDays(LastTrainingDay.DayNumber - Today.DayNumber + 1));

        // Act
        using HttpResponseMessage joined = await client.PostAsync(new Uri("/members", UriKind.Relative), content: null).ConfigureAwait(false);

        // Assert: GET /members/me answers the newest membership, for the member who was there before
        using HttpResponseMessage after = await client.GetAsync(mine).ConfigureAwait(false);
        using JsonDocument body = await Body(after).ConfigureAwait(false);
        JsonElement now = body.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That((cancelled.StatusCode, joined.StatusCode), Is.EqualTo((HttpStatusCode.OK, HttpStatusCode.Created)));
            Assert.That(now.GetProperty("memberId").GetString(), Is.EqualTo(first.RootElement.GetProperty("memberId").GetString()));
            Assert.That(
                (now.GetProperty("membershipStatus").GetString(), now.GetProperty("startDate").GetString(), now.GetProperty("lastTrainingDay").ValueKind),
                Is.EqualTo(("Active", Iso(Today), JsonValueKind.Null)));
        });
    }

    [Test]
    public async Task Join_AfterTheMembershipEndedOwingAFee_Returns409WithItsCode()
    {
        // Arrange (#1309): cancelled, a monthly charge declined while Opsagt (#920), then Afsluttet with that fee owed
        using HttpClient client = await JoinedClient().ConfigureAwait(false);
        using HttpResponseMessage before = await client.GetAsync(new Uri("/members/me", UriKind.Relative)).ConfigureAwait(false);
        using JsonDocument first = await Body(before).ConfigureAwait(false);
        Guid memberId = first.RootElement.GetProperty("memberId").GetGuid();
        using HttpResponseMessage cancelled = await client.PostAsync(CancellationUri, content: null).ConfigureAwait(false);
        using (IServiceScope scope = App.Services.CreateScope())
        {
            IMembershipRepository memberships = scope.ServiceProvider.GetRequiredService<IMembershipRepository>();
            Membership stored = await memberships.FindByMemberIdAsync(memberId, CancellationToken.None).ConfigureAwait(false)
                ?? throw new InvalidOperationException("The member has just joined.");
            stored.RegisterDeclinedCharge(Today);
            await memberships.SaveAsync(stored, CancellationToken.None).ConfigureAwait(false);
        }

        _clock.Advance(TimeSpan.FromDays(LastTrainingDay.DayNumber - Today.DayNumber + 1));

        // Act
        using HttpResponseMessage joined = await client.PostAsync(new Uri("/members", UriKind.Relative), content: null).ConfigureAwait(false);

        // Assert
        using JsonDocument body = await Body(joined).ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That((cancelled.StatusCode, joined.StatusCode), Is.EqualTo((HttpStatusCode.OK, HttpStatusCode.Conflict)));
            Assert.That(body.RootElement.GetProperty("code").GetString(), Is.EqualTo("EndedMembershipOwesFee"));
        });
    }

    private static string Iso(DateOnly day)
    {
        return day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static async Task<JsonDocument> Body(HttpResponseMessage response)
    {
        Stream stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
        return await JsonDocument.ParseAsync(stream).ConfigureAwait(false);
    }

    private HttpClient ClientFor(string token)
    {
        HttpClient client = App.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    /// <summary>A client for a new account that has joined, with an active membership (the payment provider accepts).</summary>
    private async Task<HttpClient> JoinedClient()
    {
        HttpClient client = ClientFor(TestTokens.For(TestTokens.NewAccountId()));
        using HttpResponseMessage joined = await client.PostAsync(new Uri("/members", UriKind.Relative), content: null).ConfigureAwait(false);
        Assert.That(joined.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        return client;
    }
}
