using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using FitLife.Health;
using MembershipService.Application;
using MembershipService.Domain;
using MembershipService.Repositories;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace MembershipService.IntegrationTests;

/// <summary>
/// A refused save (#945) answers 409 problem details with <c>code: ConcurrentChange</c>, never a 500, as Booking's do (#245).
/// The stored repository is wrapped, so a test can refuse its saves as if a job had saved the membership meanwhile.
/// </summary>
public sealed class ConcurrentChangeApiTests
{
    private readonly MongoDbFixture _mongo;
    private readonly MembershipFactory _factory;
    private readonly RefuseSwitch _refuse = new();
    private WebApplicationFactory<Program>? _app;

    public ConcurrentChangeApiTests()
    {
        _mongo = new MongoDbFixture();
        _factory = new MembershipFactory(_mongo);
    }

    private WebApplicationFactory<Program> App => _app ?? throw new InvalidOperationException("MongoDB isn't started");

    [OneTimeSetUp]
    public async Task StartMongoDb()
    {
        await _mongo.StartAsync().ConfigureAwait(false);
        _app = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(RefuseSavesWhenSwitchedOn));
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

    [SetUp]
    public void SavesAreStored()
    {
        _refuse.On = false;
    }

    [Test]
    public async Task Cancel_WhenTheSaveIsRefused_Returns409ConcurrentChange()
    {
        // Arrange
        using HttpClient client = await JoinedClient().ConfigureAwait(false);
        _refuse.On = true;

        // Act
        using HttpResponseMessage response = await client.PostAsync(new Uri("/members/me/cancellation", UriKind.Relative), content: null).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(await Code(response).ConfigureAwait(false), Is.EqualTo("ConcurrentChange"));
    }

    [Test]
    public async Task Pause_WhenTheSaveIsRefused_Returns409ConcurrentChange()
    {
        // Arrange
        using HttpClient client = await JoinedClient().ConfigureAwait(false);
        DateOnly today = DanishDate.Today(TimeProvider.System); // Membership's today (#1295)
        DateOnly nextMonth = new DateOnly(today.Year, today.Month, 1).AddMonths(1); // whole months from next month (#1108)
        string period = $"{{\"from\":\"{Iso(nextMonth)}\",\"to\":\"{Iso(nextMonth.AddMonths(1).AddDays(-1))}\"}}";
        using var content = new StringContent(period, Encoding.UTF8, "application/json");
        _refuse.On = true;

        // Act
        using HttpResponseMessage response = await client.PutAsync(new Uri("/members/me/pause", UriKind.Relative), content).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(await Code(response).ConfigureAwait(false), Is.EqualTo("ConcurrentChange"));
    }

    private static string Iso(DateOnly day)
    {
        return day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static async Task<string?> Code(HttpResponseMessage response)
    {
        Stream stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
        using JsonDocument body = await JsonDocument.ParseAsync(stream).ConfigureAwait(false);
        if (!body.RootElement.TryGetProperty("code", out JsonElement code))
        {
            return null;
        }

        return code.GetString();
    }

    private void RefuseSavesWhenSwitchedOn(IServiceCollection services)
    {
        services.AddSingleton<IMembershipRepository>(WrapStored);
    }

    private RefusingMemberships WrapStored(IServiceProvider provider)
    {
        return new RefusingMemberships(ActivatorUtilities.CreateInstance<MongoMembershipRepository>(provider), _refuse);
    }

    private async Task<HttpClient> JoinedClient()
    {
        HttpClient client = App.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestTokens.For(TestTokens.NewAccountId()));
        using HttpResponseMessage joined = await client.PostAsync(new Uri("/members", UriKind.Relative), content: null).ConfigureAwait(false);
        Assert.That(joined.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        return client;
    }

    /// <summary>Whether saves are refused now.</summary>
    private sealed class RefuseSwitch
    {
        public bool On { get; set; }
    }

    /// <summary>The stored memberships, whose saves are refused while the switch is on.</summary>
    private sealed class RefusingMemberships(IMembershipRepository stored, RefuseSwitch refuse) : IMembershipRepository
    {
        public Task AddAsync(Membership membership, CancellationToken cancellationToken)
        {
            return stored.AddAsync(membership, cancellationToken);
        }

        public Task RemoveAsync(Guid membershipId, CancellationToken cancellationToken)
        {
            return stored.RemoveAsync(membershipId, cancellationToken);
        }

        public Task SaveAsync(Membership membership, CancellationToken cancellationToken)
        {
            if (refuse.On)
            {
                return Task.FromException(new ConcurrencyConflictException("Saved by a job since it was read."));
            }

            return stored.SaveAsync(membership, cancellationToken);
        }

        public Task SaveAsync(Membership membership, IReadOnlyList<PendingEvent> pendingEvents, CancellationToken cancellationToken)
        {
            if (refuse.On)
            {
                return Task.FromException(new ConcurrencyConflictException("Saved by a job since it was read."));
            }

            return stored.SaveAsync(membership, pendingEvents, cancellationToken);
        }

        public Task<IReadOnlyList<Guid>> ListMemberIdsAsync(CancellationToken cancellationToken)
        {
            return stored.ListMemberIdsAsync(cancellationToken);
        }

        public Task<Membership?> FindByMemberIdAsync(Guid memberId, CancellationToken cancellationToken)
        {
            return stored.FindByMemberIdAsync(memberId, cancellationToken);
        }
    }
}
