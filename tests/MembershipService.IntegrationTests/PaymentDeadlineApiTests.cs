using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using MembershipService.Domain;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace MembershipService.IntegrationTests;

/// <summary><c>GET /members/me</c> answers the Betalingsfrist of a membership with Betaling mangler, and none otherwise (#1023).</summary>
public sealed class PaymentDeadlineApiTests
{
    private readonly MongoDbFixture _mongo;
    private readonly MembershipFactory _factory;
    private readonly WebApplicationFactory<Program> _app;
    private readonly SwitchablePaymentProvider _payments = new();

    public PaymentDeadlineApiTests()
    {
        // The factory reads the container's port when the first client is created, after StartMongoDb
        _mongo = new MongoDbFixture();
        _factory = new MembershipFactory(_mongo);
        _app = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<IPaymentProvider>(_payments)));
    }

    [OneTimeSetUp]
    public async Task StartMongoDb()
    {
        await _mongo.StartAsync().ConfigureAwait(false);
    }

    [OneTimeTearDown]
    public async Task Stop()
    {
        await _app.DisposeAsync().ConfigureAwait(false);
        await _factory.DisposeAsync().ConfigureAwait(false);
        await _mongo.DisposeAsync().ConfigureAwait(false);
    }

    [Test]
    public async Task GetMine_WithPaymentMissing_AnswersThePaymentDeadlineSevenDaysAfterTheStart()
    {
        // Arrange: the first charge is declined, so payment went missing the day the membership started
        _payments.Paid = false;
        using HttpClient client = ClientFor(TestTokens.For(TestTokens.NewAccountId()));
        using HttpResponseMessage join = await Join(client).ConfigureAwait(false);

        // Act
        using JsonDocument body = await Mine(client).ConfigureAwait(false);

        // Assert
        JsonElement mine = body.RootElement;
        Assert.That(mine.GetProperty("membershipStatus").GetString(), Is.EqualTo("PaymentMissing"));
        var startDate = DateOnly.Parse(mine.GetProperty("startDate").GetString() ?? string.Empty, CultureInfo.InvariantCulture);
        Assert.That(mine.GetProperty("paymentDeadline").GetString(), Is.EqualTo(startDate.AddDays(7).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
    }

    [Test]
    public async Task GetMine_WhenActive_AnswersNoPaymentDeadline()
    {
        // Arrange
        _payments.Paid = true;
        using HttpClient client = ClientFor(TestTokens.For(TestTokens.NewAccountId()));
        using HttpResponseMessage join = await Join(client).ConfigureAwait(false);

        // Act
        using JsonDocument body = await Mine(client).ConfigureAwait(false);

        // Assert
        JsonElement mine = body.RootElement;
        Assert.That(mine.GetProperty("membershipStatus").GetString(), Is.EqualTo("Active"));
        Assert.That(mine.GetProperty("paymentDeadline").ValueKind, Is.EqualTo(JsonValueKind.Null));
    }

    [Test]
    public async Task GetMine_WithPaymentMissingCancelled_AnswersThePaymentDeadline()
    {
        // Arrange (#1174): the first charge is declined, then the member cancels before the deadline
        _payments.Paid = false;
        using HttpClient client = ClientFor(TestTokens.For(TestTokens.NewAccountId()));
        using HttpResponseMessage join = await Join(client).ConfigureAwait(false);
        using HttpResponseMessage cancel = await client.PostAsync(new Uri("/members/me/cancellation", UriKind.Relative), content: null).ConfigureAwait(false);

        // Act
        using JsonDocument body = await Mine(client).ConfigureAwait(false);

        // Assert: /mit-medlemskab keeps telling the member (#1023)
        JsonElement mine = body.RootElement;
        var startDate = DateOnly.Parse(mine.GetProperty("startDate").GetString() ?? string.Empty, CultureInfo.InvariantCulture);
        Assert.That(
            (mine.GetProperty("membershipStatus").GetString(), mine.GetProperty("paymentDeadline").GetString()),
            Is.EqualTo(("Cancelled", startDate.AddDays(7).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))));
    }

    private HttpClient ClientFor(string token)
    {
        HttpClient client = _app.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static Task<HttpResponseMessage> Join(HttpClient client)
    {
        return client.PostAsync(new Uri("/members", UriKind.Relative), content: null);
    }

    private static async Task<JsonDocument> Mine(HttpClient client)
    {
        using HttpResponseMessage response = await client.GetAsync(new Uri("/members/me", UriKind.Relative)).ConfigureAwait(false);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        return JsonDocument.Parse(json);
    }

    private sealed class SwitchablePaymentProvider : IPaymentProvider
    {
        public bool Paid { get; set; } = true;

        public Task<bool> ChargeMembershipFeeAsync(Guid memberId, decimal amountDkk, CancellationToken cancellationToken)
        {
            return Task.FromResult(Paid);
        }
    }
}
