using System.Collections.Concurrent;
using System.Net;
using System.Text;
using FitLife.Contracts.Testing;
using FitLife.Correlation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Logging.Abstractions;
using NotificationService.Clients;

namespace NotificationService.Tests.Clients;

/// <summary>
/// Notification asks Membership who the member behind an account is, for <c>GET /notifications/mine</c> (#1028). The real
/// registration, with a stub handler in place of Membership and shorter resilience delays, so no test waits seconds.
/// </summary>
public sealed class MembershipClientTests
{
    private const string BearerToken = "the-members-own-token";
    private static readonly Guid AccountId = Guid.Parse("3f2b8c1d-4e5a-4b6c-8d7e-9f0a1b2c3d4e");
    private static readonly Guid MemberId = Guid.Parse("7d0f6c1a-2b3c-4d5e-8f90-a1b2c3d4e5f6");

    // Every answer the stub gave in the current test, so the fake can't drift from Membership's contract (#522)
    private static readonly ConcurrentQueue<FakeAnswer> Served = new();

    [TearDown]
    public void TheFakesAnswers_AreInMembershipsContract()
    {
        IReadOnlyList<string> missing = OpenApiContracts.Missing("membershipservice", Served);
        Served.Clear();
        Assert.That(missing, Is.Empty, "The stub answers with something contracts/openapi/membershipservice.json doesn't have.");
    }

    [Test]
    public async Task FindMemberAsync_WhenMembershipAnswers200_ReturnsTheMemberId()
    {
        // Arrange
        using var membership = new StubMembership(HttpStatusCode.OK);
        using ServiceProvider services = Services(membership);

        // Act
        MembershipLookup result = await Find(services).ConfigureAwait(false);

        // Assert
        Assert.That(result, Is.EqualTo(MembershipLookup.Found(MemberId)));
    }

    [Test]
    public async Task FindMemberAsync_WhenMembershipAnswers404_ReturnsNotAMember()
    {
        // Arrange
        using var membership = new StubMembership(HttpStatusCode.NotFound);
        using ServiceProvider services = Services(membership);

        // Act
        MembershipLookup result = await Find(services).ConfigureAwait(false);

        // Assert
        Assert.That(result, Is.EqualTo(MembershipLookup.NotAMember));
    }

    [Test]
    public async Task FindMemberAsync_WhenTheFirstAnswerIs500_TriesAgainAndReturnsTheMember()
    {
        // Arrange
        using var membership = new StubMembership(HttpStatusCode.InternalServerError, HttpStatusCode.OK);
        using ServiceProvider services = Services(membership);

        // Act
        MembershipLookup result = await Find(services).ConfigureAwait(false);

        // Assert
        Assert.That(result, Is.EqualTo(MembershipLookup.Found(MemberId)));
    }

    [Test]
    public async Task FindMemberAsync_WhenMembershipKeepsAnswering500_ReturnsUnavailable()
    {
        // Arrange
        using var membership = new StubMembership(HttpStatusCode.InternalServerError);
        using ServiceProvider services = Services(membership);

        // Act
        MembershipLookup result = await Find(services).ConfigureAwait(false);

        // Assert
        Assert.That(result, Is.EqualTo(MembershipLookup.Unavailable));
    }

    [Test]
    public async Task FindMemberAsync_WhenTheAnswerCannotBeRead_ReturnsUnavailable()
    {
        // Arrange
        using var membership = new StubMembership(HttpStatusCode.OK) { Body = "not json" };
        using ServiceProvider services = Services(membership);

        // Act
        MembershipLookup result = await Find(services).ConfigureAwait(false);

        // Assert
        Assert.That(result, Is.EqualTo(MembershipLookup.Unavailable));
    }

    [Test]
    public async Task FindMemberAsync_WhenTheAnswerIsEmpty_ReturnsUnavailable()
    {
        // Arrange
        using var membership = new StubMembership(HttpStatusCode.OK) { Body = "null" };
        using ServiceProvider services = Services(membership);

        // Act
        MembershipLookup result = await Find(services).ConfigureAwait(false);

        // Assert
        Assert.That(result, Is.EqualTo(MembershipLookup.Unavailable));
    }

    [TestCase("""{"isActive": true}""")] // no memberId: it must not become Guid.Empty
    [TestCase("""{"memberId": null, "isActive": true}""")]
    public async Task FindMemberAsync_WhenTheAnswerLacksTheMemberId_ReturnsUnavailable(string body)
    {
        // Arrange
        using var membership = new StubMembership(HttpStatusCode.OK) { Body = body };
        using ServiceProvider services = Services(membership);

        // Act
        MembershipLookup result = await Find(services).ConfigureAwait(false);

        // Assert
        Assert.That(result, Is.EqualTo(MembershipLookup.Unavailable));
    }

    [Test]
    public async Task FindMemberAsync_WhenMembershipCannotBeReached_ReturnsUnavailable()
    {
        // Arrange
        using var membership = StubMembership.ThatCannotBeReached();
        using ServiceProvider services = Services(membership);

        // Act
        MembershipLookup result = await Find(services).ConfigureAwait(false);

        // Assert
        Assert.That(result, Is.EqualTo(MembershipLookup.Unavailable));
    }

    [Test]
    public async Task FindMemberAsync_SendsTheBearerTokenAndTheCorrelationId()
    {
        // Arrange
        using var membership = new StubMembership(HttpStatusCode.OK);
        using ServiceProvider services = Services(membership);

        // Act
        using (CorrelationContext.Begin(NullLogger.Instance, "correlation-1"))
        {
            await Find(services).ConfigureAwait(false);
        }

        // Assert: the account's lookup, with the member's own token, so Membership allows it
        Assert.Multiple(() =>
        {
            Assert.That(membership.Path, Is.EqualTo($"/members/by-account/{AccountId}"));
            Assert.That(membership.Authorization, Is.EqualTo($"Bearer {BearerToken}"));
            Assert.That(membership.CorrelationId, Is.EqualTo("correlation-1"));
        });
    }

    [Test]
    public async Task FindMemberAsync_WithoutABaseUrl_ThrowsAndNamesTheKey()
    {
        // Arrange
        using var membership = new StubMembership(HttpStatusCode.OK);
        using ServiceProvider services = Services(membership, baseUrl: null);

        // Act
        InvalidOperationException? failure = null;
        try
        {
            await Find(services).ConfigureAwait(false);
        }
        catch (InvalidOperationException exception)
        {
            failure = exception;
        }

        // Assert
        Assert.That(failure?.Message, Does.Contain(MembershipClient.BaseUrlConfigurationKey));
    }

    [Test]
    public void AddMembershipClient_WithItsDefaults_GivesTheMembershipClient()
    {
        // Arrange: the resilience settings are required, as Booking's are (#991)
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                [MembershipClient.BaseUrlConfigurationKey] = "https://membership.test",
                [$"{MembershipClientRegistration.ResilienceConfigurationKey}:Retry:MaxRetryAttempts"] = "1",
            })
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton(configuration);
        services.AddMembershipClient();
        using ServiceProvider provider = services.BuildServiceProvider();

        // Act
        IMembershipClient client = provider.GetRequiredService<IMembershipClient>();

        // Assert
        Assert.That(client, Is.InstanceOf<MembershipClient>());
    }

    private static Task<MembershipLookup> Find(ServiceProvider services)
    {
        return services.GetRequiredService<IMembershipClient>().FindMemberAsync(AccountId, BearerToken, CancellationToken.None);
    }

    private static ServiceProvider Services(
        StubMembership membership, string? baseUrl = "https://membership.test", Action<HttpStandardResilienceOptions>? configure = null)
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal) { [MembershipClient.BaseUrlConfigurationKey] = baseUrl })
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton(configuration);
        services.AddMembershipClient(options =>
        {
            ShortDelays(options);
            configure?.Invoke(options);
        });
        services.ConfigureHttpClientDefaults(client => client.ConfigurePrimaryHttpMessageHandler(() => membership));
        return services.BuildServiceProvider();
    }

    // The standard handler's rules with milliseconds instead of seconds
    private static void ShortDelays(HttpStandardResilienceOptions options)
    {
        options.Retry.Delay = TimeSpan.Zero;
        options.AttemptTimeout.Timeout = TimeSpan.FromMilliseconds(100);
        options.TotalRequestTimeout.Timeout = TimeSpan.FromMilliseconds(500);
        options.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(1);
    }

    /// <summary>Membership's lookup: answers with the given statuses in turn, the last one from then on.</summary>
    private sealed class StubMembership : HttpMessageHandler
    {
        private readonly Queue<HttpStatusCode> _statuses;
        private readonly bool _cannotBeReached;

        public StubMembership(params HttpStatusCode[] statuses)
        {
            _statuses = new Queue<HttpStatusCode>(statuses);
        }

        private StubMembership(bool cannotBeReached)
        {
            _statuses = new Queue<HttpStatusCode>();
            _cannotBeReached = cannotBeReached;
        }

        public string? Path { get; private set; }

        public string? Authorization { get; private set; }

        public string? CorrelationId { get; private set; }

        public string Body { get; init; } = $$"""{ "memberId": "{{MemberId}}", "membershipStatus": "Active", "isActive": true }""";

        public static StubMembership ThatCannotBeReached()
        {
            return new StubMembership(cannotBeReached: true);
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Path = request.RequestUri?.AbsolutePath;
            Authorization = request.Headers.Authorization?.ToString();
            if (request.Headers.TryGetValues(CorrelationContext.HeaderName, out IEnumerable<string>? ids))
            {
                CorrelationId = ids.Single();
            }

            if (_cannotBeReached)
            {
                throw new HttpRequestException("No connection could be made to Membership.");
            }

            HttpStatusCode status = _statuses.Peek();
            if (_statuses.Count > 1)
            {
                _statuses.Dequeue();
            }

            Served.Enqueue(new FakeAnswer(request.Method, request.RequestUri?.AbsolutePath ?? string.Empty, status));
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(Body, Encoding.UTF8, "application/json") });
        }
    }
}
