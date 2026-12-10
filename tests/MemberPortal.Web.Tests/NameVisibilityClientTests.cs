using System.Net;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Identity;
using MemberPortal.Web.Clients.Membership;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>The portal's calls for the first names of others, and for the member's own choice (#1145).</summary>
public sealed class NameVisibilityClientTests
{
    private static readonly Guid Anna = new("11111111-1111-4111-8111-111111111111");
    private static readonly Guid Bo = new("22222222-2222-4222-8222-222222222222");

    [Test]
    public async Task GetFirstNamesAsync_AsksForAllTheMembersInOneCall()
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.OK, """["Anna","Bo"]""");
        await using ServiceProvider services = Services(gateway);

        // Act
        IReadOnlyList<string> names = await Client(services).GetFirstNamesAsync([Anna, Bo], CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(gateway.Uris, Is.EqualTo(new[] { new Uri($"https://gateway.test/api/membership/members/first-names?memberId={Anna}&memberId={Bo}") }));
            Assert.That(string.Join(" | ", names), Is.EqualTo("Anna | Bo"));
        });
    }

    [Test]
    public async Task GetFirstNamesAsync_WithManyMembers_AsksFiftyAtATime()
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.OK, """["Anna"]""");
        await using ServiceProvider services = Services(gateway);
        Guid[] members = [.. Enumerable.Range(0, 51).Select(_ => Guid.NewGuid())];

        // Act
        IReadOnlyList<string> names = await Client(services).GetFirstNamesAsync(members, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(gateway.Uris, Has.Count.EqualTo(2));
        Assert.That(string.Join(" | ", names), Is.EqualTo("Anna | Anna"));
    }

    [TestCase(HttpStatusCode.Forbidden, "[]")]
    [TestCase(HttpStatusCode.InternalServerError, "[]")]
    [TestCase(HttpStatusCode.OK, "not json")]
    [TestCase(HttpStatusCode.OK, "null")]
    public async Task GetFirstNamesAsync_OnAnythingElse_ThrowsMembershipUnavailable(HttpStatusCode status, string body)
    {
        // Arrange
        using var gateway = new RecordingGateway(status, body);
        await using ServiceProvider services = Services(gateway);
        INameVisibilityClient client = Client(services);

        // Act & Assert
        await Assert.ThatAsync(() => client.GetFirstNamesAsync([Anna], CancellationToken.None), Throws.TypeOf<MembershipUnavailableException>()).ConfigureAwait(false);
    }

    [TestCase(true, "{\"visible\":true}")]
    [TestCase(false, "{\"visible\":false}")]
    public async Task ChooseAsync_SendsTheChoice(bool visible, string expectedBody)
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.NoContent, string.Empty);
        await using ServiceProvider services = Services(gateway);

        // Act
        ClientResult<int?> answer = await Client(services).ChooseAsync(visible, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(gateway.Uris, Is.EqualTo(new[] { new Uri("https://gateway.test/api/membership/members/me/name-visibility") }));
            Assert.That(gateway.Body, Is.EqualTo(expectedBody));
            Assert.That(answer.IsOk, Is.True);
        });
    }

    [Test]
    public async Task ChooseAsync_WhenNotAMember_IsAProblem()
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.NotFound, "{}");
        await using ServiceProvider services = Services(gateway);

        // Act
        ClientResult<int?> answer = await Client(services).ChooseAsync(visible: true, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(answer, Is.EqualTo(ClientResult.Problem<int?>(HttpStatusCode.NotFound, string.Empty)));
    }

    [Test]
    public async Task ChooseAsync_OnAnError_ThrowsMembershipUnavailable()
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.InternalServerError, "{}");
        await using ServiceProvider services = Services(gateway);
        INameVisibilityClient client = Client(services);

        // Act & Assert
        await Assert.ThatAsync(() => client.ChooseAsync(visible: true, CancellationToken.None), Throws.TypeOf<MembershipUnavailableException>()).ConfigureAwait(false);
    }

    private static INameVisibilityClient Client(ServiceProvider services)
    {
        return services.GetRequiredService<INameVisibilityClient>();
    }

    private static ServiceProvider Services(RecordingGateway gateway)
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
}
