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
/// The portal reads the member's own membership with <c>GET api/membership/members/me</c> through the gateway (#624).
/// The real registration, with a stub handler in place of the gateway. Joining is in <see cref="MembershipClientTests"/>.
/// </summary>
public sealed class MyMembershipClientTests
{
    private const string MyMembership = """{"memberId":"0b6f5f7e-2f0c-4b8e-9a51-6d2f4c1e7a90","membershipType":"Standard","membershipStatus":"Paused","isActive":false,"startDate":"2026-11-03"}""";
    private const string PausedMembership = """{"memberId":"0b6f5f7e-2f0c-4b8e-9a51-6d2f4c1e7a90","membershipType":"Standard","membershipStatus":"Paused","isActive":false,"startDate":"2026-11-03","pausedFrom":"2026-12-01","pausedTo":"2026-12-31"}""";
    private const string ActiveMembership = """{"memberId":"0b6f5f7e-2f0c-4b8e-9a51-6d2f4c1e7a90","membershipType":"Standard","membershipStatus":"Active","isActive":true,"startDate":"2026-11-03"}""";
    private const string Cancellation = """{"lastTrainingDay":"2027-01-31"}""";

    [Test]
    public async Task GetMyMembershipAsync_GetsFromMembershipThroughTheGateway()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.OK, MyMembership);
        using ServiceProvider services = Services(gateway);

        // Act
        await GetMyMembership(services).ConfigureAwait(false);

        // Assert
        Assert.That(gateway.Method, Is.EqualTo(HttpMethod.Get));
        Assert.That(gateway.Uri, Is.EqualTo(new Uri("https://gateway.test/api/membership/members/me")));
    }

    [Test]
    public async Task GetMyMembershipAsync_On200_ReadsTheMembership()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.OK, MyMembership);
        using ServiceProvider services = Services(gateway);

        // Act
        MyMembershipResponse? membership = await GetMyMembership(services).ConfigureAwait(false);

        // Assert
        Assert.That(membership, Is.EqualTo(new MyMembershipResponse(
            new Guid("0b6f5f7e-2f0c-4b8e-9a51-6d2f4c1e7a90"), "Standard", "Paused", IsActive: false, new DateOnly(2026, 11, 3))));
    }

    [Test]
    public async Task GetMyMembershipAsync_On404_ReturnsNoMembership()
    {
        // Arrange: the account has not joined
        using var gateway = new StubGateway(HttpStatusCode.NotFound, string.Empty);
        using ServiceProvider services = Services(gateway);

        // Act
        MyMembershipResponse? membership = await GetMyMembership(services).ConfigureAwait(false);

        // Assert
        Assert.That(membership, Is.Null);
    }

    [TestCase(HttpStatusCode.Unauthorized)]
    [TestCase(HttpStatusCode.InternalServerError)]
    public async Task GetMyMembershipAsync_OnAnotherError_ThrowsMembershipUnavailable(HttpStatusCode status)
    {
        // Arrange
        using var gateway = new StubGateway(status, "{}");
        using ServiceProvider services = Services(gateway);

        // Act & Assert
        await Assert.ThatAsync(() => GetMyMembership(services), Throws.TypeOf<MembershipUnavailableException>()).ConfigureAwait(false);
    }

    [TestCase("not json")]
    [TestCase("null")]
    public async Task GetMyMembershipAsync_WhenTheBodyIsNotAMembership_ThrowsMembershipUnavailable(string body)
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.OK, body);
        using ServiceProvider services = Services(gateway);

        // Act & Assert
        await Assert.ThatAsync(() => GetMyMembership(services), Throws.TypeOf<MembershipUnavailableException>()).ConfigureAwait(false);
    }

    [Test]
    public async Task GetMyMembershipAsync_WhenTheGatewayCantBeReached_ThrowsMembershipUnavailable()
    {
        // Arrange
        using var gateway = new StubGateway(new HttpRequestException("No connection could be made."));
        using ServiceProvider services = Services(gateway);

        // Act & Assert
        await Assert.ThatAsync(() => GetMyMembership(services), Throws.TypeOf<MembershipUnavailableException>()).ConfigureAwait(false);
    }

    [Test]
    public async Task GetMyMembershipAsync_WhenMembershipDoesNotAnswerInTime_ThrowsMembershipUnavailable()
    {
        // Arrange: HttpClient's timeout arrives as a TaskCanceledException
        using var gateway = new StubGateway(new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout."));
        using ServiceProvider services = Services(gateway);

        // Act & Assert
        await Assert.ThatAsync(() => GetMyMembership(services), Throws.TypeOf<MembershipUnavailableException>()).ConfigureAwait(false);
    }

    [Test]
    public async Task PayAsync_PostsToMembershipThroughTheGatewayWithoutABody()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.OK, ActiveMembership);
        using ServiceProvider services = Services(gateway);

        // Act
        await Pay(services).ConfigureAwait(false);

        // Assert
        Assert.That(gateway.Method, Is.EqualTo(HttpMethod.Post));
        Assert.That(gateway.Uri, Is.EqualTo(new Uri("https://gateway.test/api/membership/members/me/payment")));
        Assert.That(gateway.HadBody, Is.False);
    }

    [Test]
    public async Task PayAsync_On200_ReturnsTheMembershipFromTheAnswer()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.OK, ActiveMembership);
        using ServiceProvider services = Services(gateway);

        // Act
        PaymentAnswer answer = await Pay(services).ConfigureAwait(false);

        // Assert
        Assert.That(answer, Is.EqualTo(new PaymentAnswer(
            new MyMembershipResponse(new Guid("0b6f5f7e-2f0c-4b8e-9a51-6d2f4c1e7a90"), "Standard", "Active", IsActive: true, new DateOnly(2026, 11, 3)),
            RejectionCode: null)));
    }

    [TestCase("ChargeDeclined")]
    [TestCase("NothingIsOwed")]
    public async Task PayAsync_On409_ReturnsTheCode(string code)
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.Conflict, $$"""{"title":"Rejected","status":409,"code":"{{code}}"}""");
        using ServiceProvider services = Services(gateway);

        // Act
        PaymentAnswer answer = await Pay(services).ConfigureAwait(false);

        // Assert
        Assert.That(answer, Is.EqualTo(new PaymentAnswer(Membership: null, code)));
    }

    [TestCase(HttpStatusCode.Conflict, """{"title":"Rejected","status":409}""")]
    [TestCase(HttpStatusCode.Conflict, "not json")]
    [TestCase(HttpStatusCode.NotFound, "")]
    public async Task PayAsync_OnAnAnswerWithoutACode_ReturnsNoMembershipAndNoCode(HttpStatusCode status, string body)
    {
        // Arrange
        using var gateway = new StubGateway(status, body);
        using ServiceProvider services = Services(gateway);

        // Act
        PaymentAnswer answer = await Pay(services).ConfigureAwait(false);

        // Assert
        Assert.That(answer, Is.EqualTo(new PaymentAnswer(Membership: null, RejectionCode: null)));
    }

    [TestCase(HttpStatusCode.InternalServerError, "{}")]
    [TestCase(HttpStatusCode.OK, "not json")]
    [TestCase(HttpStatusCode.OK, "null")]
    public async Task PayAsync_OnAnErrorOrABodyThatIsNotAMembership_ThrowsMembershipUnavailable(HttpStatusCode status, string body)
    {
        // Arrange
        using var gateway = new StubGateway(status, body);
        using ServiceProvider services = Services(gateway);

        // Act & Assert
        await Assert.ThatAsync(() => Pay(services), Throws.TypeOf<MembershipUnavailableException>()).ConfigureAwait(false);
    }

    [Test]
    public async Task PayAsync_WhenTheGatewayCantBeReached_ThrowsMembershipUnavailable()
    {
        // Arrange
        using var gateway = new StubGateway(new HttpRequestException("No connection could be made."));
        using ServiceProvider services = Services(gateway);

        // Act & Assert
        await Assert.ThatAsync(() => Pay(services), Throws.TypeOf<MembershipUnavailableException>()).ConfigureAwait(false);
    }

    [Test]
    public async Task PayAsync_WhenMembershipDoesNotAnswerInTime_ThrowsMembershipUnavailable()
    {
        // Arrange
        using var gateway = new StubGateway(new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout."));
        using ServiceProvider services = Services(gateway);

        // Act & Assert
        await Assert.ThatAsync(() => Pay(services), Throws.TypeOf<MembershipUnavailableException>()).ConfigureAwait(false);
    }

    [Test]
    public async Task PauseAsync_PutsTheTwoDatesToMembershipThroughTheGateway()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.OK, PausedMembership);
        using ServiceProvider services = Services(gateway);

        // Act
        await Pause(services).ConfigureAwait(false);

        // Assert
        Assert.That(gateway.Method, Is.EqualTo(HttpMethod.Put));
        Assert.That(gateway.Uri, Is.EqualTo(new Uri("https://gateway.test/api/membership/members/me/pause")));
        Assert.That(gateway.Body, Is.EqualTo("""{"from":"2026-12-01","to":"2026-12-31"}"""));
    }

    [Test]
    public async Task PauseAsync_On200_ReturnsTheMembershipFromTheAnswer()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.OK, PausedMembership);
        using ServiceProvider services = Services(gateway);

        // Act
        PauseAnswer answer = await Pause(services).ConfigureAwait(false);

        // Assert
        Assert.That(answer, Is.EqualTo(new PauseAnswer(
            new MyMembershipResponse(
                new Guid("0b6f5f7e-2f0c-4b8e-9a51-6d2f4c1e7a90"), "Standard", "Paused", IsActive: false, new DateOnly(2026, 11, 3), new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31)),
            RejectionCode: null)));
    }

    [TestCase("PauseStartsInThePast")]
    [TestCase("MembershipNotActive")]
    public async Task PauseAsync_On409_ReturnsTheCode(string code)
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.Conflict, $$"""{"title":"Rejected","status":409,"code":"{{code}}"}""");
        using ServiceProvider services = Services(gateway);

        // Act
        PauseAnswer answer = await Pause(services).ConfigureAwait(false);

        // Assert
        Assert.That(answer, Is.EqualTo(new PauseAnswer(Membership: null, code)));
    }

    [TestCase(HttpStatusCode.NotFound, "")]
    [TestCase(HttpStatusCode.BadRequest, """{"errors":{"from":["Both from and to are needed."]}}""")]
    public async Task PauseAsync_OnAnAnswerWithoutACode_ReturnsNoMembershipAndNoCode(HttpStatusCode status, string body)
    {
        // Arrange
        using var gateway = new StubGateway(status, body);
        using ServiceProvider services = Services(gateway);

        // Act
        PauseAnswer answer = await Pause(services).ConfigureAwait(false);

        // Assert
        Assert.That(answer, Is.EqualTo(new PauseAnswer(Membership: null, RejectionCode: null)));
    }

    [Test]
    public async Task EndPauseAsync_DeletesThePauseThroughTheGateway()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.OK, PausedMembership);
        using ServiceProvider services = Services(gateway);

        // Act
        await services.GetRequiredService<IMembershipClient>().EndPauseAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(gateway.Method, Is.EqualTo(HttpMethod.Delete));
        Assert.That(gateway.Uri, Is.EqualTo(new Uri("https://gateway.test/api/membership/members/me/pause")));
    }

    [Test]
    public async Task EndPauseAsync_On409_ReturnsTheCode()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.Conflict, """{"title":"Rejected","status":409,"code":"NoPauseToEnd"}""");
        using ServiceProvider services = Services(gateway);

        // Act
        PauseAnswer answer = await services.GetRequiredService<IMembershipClient>().EndPauseAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(answer, Is.EqualTo(new PauseAnswer(Membership: null, "NoPauseToEnd")));
    }

    [TestCase(HttpStatusCode.InternalServerError, "{}")]
    [TestCase(HttpStatusCode.OK, "not json")]
    [TestCase(HttpStatusCode.OK, "null")]
    public async Task PauseAsync_OnAnErrorOrABodyThatIsNotAMembership_ThrowsMembershipUnavailable(HttpStatusCode status, string body)
    {
        // Arrange
        using var gateway = new StubGateway(status, body);
        using ServiceProvider services = Services(gateway);

        // Act & Assert
        await Assert.ThatAsync(() => Pause(services), Throws.TypeOf<MembershipUnavailableException>()).ConfigureAwait(false);
    }

    [Test]
    public async Task EndPauseAsync_WhenTheGatewayCantBeReached_ThrowsMembershipUnavailable()
    {
        // Arrange
        using var gateway = new StubGateway(new HttpRequestException("No connection could be made."));
        using ServiceProvider services = Services(gateway);

        // Act & Assert
        await Assert.ThatAsync(
            () => services.GetRequiredService<IMembershipClient>().EndPauseAsync(CancellationToken.None), Throws.TypeOf<MembershipUnavailableException>()).ConfigureAwait(false);
    }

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
        CancellationAnswer answer = await Cancel(services).ConfigureAwait(false);

        // Assert
        Assert.That(answer, Is.EqualTo(new CancellationAnswer(new DateOnly(2027, 1, 31), RejectionCode: null)));
    }

    [Test]
    public async Task CancelAsync_On409_ReturnsTheCode()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.Conflict, """{"title":"Rejected","status":409,"code":"MembershipAlreadyCancelled"}""");
        using ServiceProvider services = Services(gateway);

        // Act
        CancellationAnswer answer = await Cancel(services).ConfigureAwait(false);

        // Assert
        Assert.That(answer, Is.EqualTo(new CancellationAnswer(LastTrainingDay: null, "MembershipAlreadyCancelled")));
    }

    [TestCase(HttpStatusCode.Conflict, """{"title":"Rejected","status":409}""")]
    [TestCase(HttpStatusCode.NotFound, "")]
    public async Task CancelAsync_OnAnAnswerWithoutACode_ReturnsNoLastTrainingDayAndNoCode(HttpStatusCode status, string body)
    {
        // Arrange
        using var gateway = new StubGateway(status, body);
        using ServiceProvider services = Services(gateway);

        // Act
        CancellationAnswer answer = await Cancel(services).ConfigureAwait(false);

        // Assert
        Assert.That(answer, Is.EqualTo(new CancellationAnswer(LastTrainingDay: null, RejectionCode: null)));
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

    [TestCase(typeof(PauseRequest), "PauseRequest")]
    [TestCase(typeof(MyMembershipResponse), "MyMembershipResponse")]
    public void PauseRecord_HasTheFieldsOfMembershipsContract(Type record, string schema)
    {
        // Arrange
        string[] contract = ContractProperties(schema);

        // Act
        string[] fields = [.. record.GetProperties().Select(property => JsonNamingPolicy.CamelCase.ConvertName(property.Name)).Order(StringComparer.Ordinal)];

        // Assert
        Assert.That(fields, Is.EqualTo(contract));
    }

    [Test]
    public void MyMembershipResponse_HasTheFieldsOfMembershipsContract()
    {
        // Arrange
        string[] contract = ContractProperties("MyMembershipResponse");

        // Act
        string[] fields = [.. typeof(MyMembershipResponse).GetProperties().Select(property => JsonNamingPolicy.CamelCase.ConvertName(property.Name)).Order(StringComparer.Ordinal)];

        // Assert
        Assert.That(fields, Is.EqualTo(contract));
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

    private static Task<PauseAnswer> Pause(ServiceProvider services)
    {
        return services.GetRequiredService<IMembershipClient>().PauseAsync(new PauseRequest(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31)), CancellationToken.None);
    }

    private static Task<PaymentAnswer> Pay(ServiceProvider services)
    {
        return services.GetRequiredService<IMembershipClient>().PayAsync(CancellationToken.None);
    }

    private static Task<CancellationAnswer> Cancel(ServiceProvider services)
    {
        return services.GetRequiredService<IMembershipClient>().CancelAsync(CancellationToken.None);
    }

    private static Task<MyMembershipResponse?> GetMyMembership(ServiceProvider services)
    {
        return services.GetRequiredService<IMembershipClient>().GetMyMembershipAsync(CancellationToken.None);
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
        private readonly Exception? _failure;

        public StubGateway(HttpStatusCode status, string body)
        {
            _status = status;
            _body = body;
        }

        public StubGateway(Exception failure)
        {
            _status = HttpStatusCode.OK;
            _body = string.Empty;
            _failure = failure;
        }

        public HttpMethod? Method { get; private set; }

        public Uri? Uri { get; private set; }

        public string? Authorization { get; private set; }

        public bool HadBody { get; private set; }

        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Method = request.Method;
            Uri = request.RequestUri;
            Authorization = request.Headers.Authorization?.ToString();
            HadBody = request.Content is not null;
            if (request.Content is not null)
            {
                Body = await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            }

            if (_failure is not null)
            {
                throw _failure;
            }

            return new HttpResponseMessage(_status) { Content = new StringContent(_body, Encoding.UTF8, "application/json") };
        }
    }
}
