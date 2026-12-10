using System.Net;
using System.Text;
using System.Text.Json;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Identity;
using MemberPortal.Web.Clients.Membership;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// The portal cancels the member's own membership with <c>POST api/membership/members/me/cancellation</c> through the
/// gateway (#210), and takes the cancellation back with <c>DELETE</c> on the same path (#1292). The real registration,
/// with a stub handler in place of the gateway. The membership's status is in <see cref="MyMembershipClientTests"/>.
/// </summary>
public sealed class MyMembershipCancellationClientTests
{
    private const string Cancellation = """{"lastTrainingDay":"2027-01-31"}""";

    private const string ActiveMembership = """{"memberId":"0b7d8c55-6f1e-4b8e-9a39-2a3c3f1f6a10","membershipType":"Standard","membershipStatus":"Active","isActive":true,"startDate":"2026-11-03"}""";

    [Test]
    public async Task CancelAsync_PostsToMembershipThroughTheGatewayWithoutABody()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.OK, Cancellation);
        using ServiceProvider services = Services(gateway);

        // Act
        await Cancel(services).ConfigureAwait(false);

        // Assert
        Assert.That(gateway.Method, Is.EqualTo(HttpMethod.Post));
        Assert.That(gateway.Uri, Is.EqualTo(new Uri("https://gateway.test/api/membership/members/me/cancellation")));
        Assert.That(gateway.HadBody, Is.False);
    }

    [Test]
    public async Task CancelAsync_On200_ReturnsTheLastTrainingDay()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.OK, Cancellation);
        using ServiceProvider services = Services(gateway);

        // Act
        ClientResult<DateOnly> answer = await Cancel(services).ConfigureAwait(false);

        // Assert
        Assert.That(answer, Is.EqualTo(ClientResult.Ok(new DateOnly(2027, 1, 31))));
    }

    [Test]
    public async Task CancelAsync_On409_ReturnsTheCode()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.Conflict, """{"title":"Rejected","status":409,"code":"MembershipAlreadyCancelled"}""");
        using ServiceProvider services = Services(gateway);

        // Act
        ClientResult<DateOnly> answer = await Cancel(services).ConfigureAwait(false);

        // Assert
        Assert.That(answer, Is.EqualTo(ClientResult.Problem<DateOnly>(HttpStatusCode.Conflict, "MembershipAlreadyCancelled")));
    }

    [TestCase(HttpStatusCode.Conflict, """{"title":"Rejected","status":409}""")]
    [TestCase(HttpStatusCode.NotFound, "")]
    public async Task CancelAsync_OnAnAnswerWithoutACode_ReturnsNoLastTrainingDayAndNoCode(HttpStatusCode status, string body)
    {
        // Arrange
        using var gateway = new StubGateway(status, body);
        using ServiceProvider services = Services(gateway);

        // Act
        ClientResult<DateOnly> answer = await Cancel(services).ConfigureAwait(false);

        // Assert
        Assert.That(answer, Is.EqualTo(ClientResult.Problem<DateOnly>(status, string.Empty)));
    }

    [TestCase(HttpStatusCode.InternalServerError, "{}")]
    [TestCase(HttpStatusCode.OK, "not json")]
    [TestCase(HttpStatusCode.OK, "null")]
    public async Task CancelAsync_OnAnErrorOrABodyThatIsNotACancellation_ThrowsMembershipUnavailable(HttpStatusCode status, string body)
    {
        // Arrange
        using var gateway = new StubGateway(status, body);
        using ServiceProvider services = Services(gateway);

        // Act & Assert
        await Assert.ThatAsync(() => Cancel(services), Throws.TypeOf<MembershipUnavailableException>()).ConfigureAwait(false);
    }

    [Test]
    public async Task WithdrawCancellationAsync_DeletesTheCancellationThroughTheGatewayWithoutABody()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.OK, ActiveMembership);
        using ServiceProvider services = Services(gateway);

        // Act
        await WithdrawCancellation(services).ConfigureAwait(false);

        // Assert
        Assert.That(gateway.Method, Is.EqualTo(HttpMethod.Delete));
        Assert.That(gateway.Uri, Is.EqualTo(new Uri("https://gateway.test/api/membership/members/me/cancellation")));
        Assert.That(gateway.HadBody, Is.False);
    }

    [Test]
    public async Task WithdrawCancellationAsync_On200_ReturnsTheMembership()
    {
        // Arrange: Membership answers with the body of GET /members/me (#1289)
        using var gateway = new StubGateway(HttpStatusCode.OK, ActiveMembership);
        using ServiceProvider services = Services(gateway);

        // Act
        ClientResult<MyMembershipResponse> answer = await WithdrawCancellation(services).ConfigureAwait(false);

        // Assert
        Assert.That(answer.IsOk, Is.True);
        Assert.That(answer.Value?.MembershipStatus, Is.EqualTo("Active"));
        Assert.That(answer.Value?.LastTrainingDay, Is.Null);
    }

    [TestCase("NoCancellationToWithdraw")]
    [TestCase("LastTrainingDayPassed")]
    public async Task WithdrawCancellationAsync_On409_ReturnsTheCode(string code)
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.Conflict, $$"""{"title":"Rejected","status":409,"code":"{{code}}"}""");
        using ServiceProvider services = Services(gateway);

        // Act
        ClientResult<MyMembershipResponse> answer = await WithdrawCancellation(services).ConfigureAwait(false);

        // Assert
        Assert.That(answer, Is.EqualTo(ClientResult.Problem<MyMembershipResponse>(HttpStatusCode.Conflict, code)));
    }

    [Test]
    public async Task WithdrawCancellationAsync_WhenMembershipAnswersAnError_ThrowsMembershipUnavailable()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.InternalServerError, "{}");
        using ServiceProvider services = Services(gateway);

        // Act & Assert
        await Assert.ThatAsync(() => WithdrawCancellation(services), Throws.TypeOf<MembershipUnavailableException>()).ConfigureAwait(false);
    }

    [Test]
    public void MembershipCancellationResponse_HasTheFieldsOfMembershipsContract()
    {
        // Arrange
        string[] contract = ContractProperties("MembershipCancellationResponse");

        // Act
        string[] fields = [.. typeof(MembershipCancellationResponse).GetProperties().Select(property => JsonNamingPolicy.CamelCase.ConvertName(property.Name)).Order(StringComparer.Ordinal)];

        // Assert
        Assert.That(fields, Is.EqualTo(contract));
    }

    private static Task<ClientResult<MyMembershipResponse>> WithdrawCancellation(ServiceProvider services)
    {
        return services.GetRequiredService<IMembershipClient>().WithdrawCancellationAsync(CancellationToken.None);
    }

    private static Task<ClientResult<DateOnly>> Cancel(ServiceProvider services)
    {
        return services.GetRequiredService<IMembershipClient>().CancelAsync(CancellationToken.None);
    }

    // The property names of one schema in the committed contracts/openapi/membershipservice.json, sorted
    private static string[] ContractProperties(string schema)
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "contracts", "openapi", "membershipservice.json")))
        {
            directory = directory.Parent;
        }

        if (directory is null)
        {
            throw new FileNotFoundException("Found no contracts/openapi/membershipservice.json above the test directory.");
        }

        using var contract = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory.FullName, "contracts", "openapi", "membershipservice.json")));
        JsonElement properties = contract.RootElement.GetProperty("components").GetProperty("schemas").GetProperty(schema).GetProperty("properties");
        return [.. properties.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal)];
    }

    private static ServiceProvider Services(StubGateway gateway)
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal) { [IdentityClient.BaseUrlConfigurationKey] = "https://gateway.test" })
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton(configuration);
        services.AddHttpContextAccessor();
        services.AddMembershipClient();
        services.ConfigureHttpClientDefaults(client => client.ConfigurePrimaryHttpMessageHandler(() => gateway));
        return services.BuildServiceProvider();
    }

    /// <summary>The gateway in front of Membership: answers with one status and body, and remembers the request.</summary>
    private sealed class StubGateway : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;
        private readonly string _body;

        public StubGateway(HttpStatusCode status, string body)
        {
            _status = status;
            _body = body;
        }

        public HttpMethod? Method { get; private set; }

        public Uri? Uri { get; private set; }

        public bool HadBody { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Method = request.Method;
            Uri = request.RequestUri;
            HadBody = request.Content is not null;
            return Task.FromResult(new HttpResponseMessage(_status) { Content = new StringContent(_body, Encoding.UTF8, "application/json") });
        }
    }
}
