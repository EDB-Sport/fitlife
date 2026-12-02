using System.Net;
using System.Text.Json;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Clients.Identity;
using MemberPortal.Web.Clients.Membership;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// Who is on a class session (#1024): the member ids come from Booking and the names from Membership. The real registration,
/// with a recording handler in place of the gateway.
/// </summary>
public sealed class ParticipantsClientTests
{
    private static readonly Guid ClassSessionId = new("0b6f5f7e-2f0c-4b8e-9a51-6d2f4c1e7a90");
    private static readonly Guid Anna = new("11111111-1111-4111-8111-111111111111");
    private static readonly Guid Bo = new("22222222-2222-4222-8222-222222222222");

    [Test]
    public async Task GetParticipantsAsync_ReadsTheReservationsAndTheWaitlist()
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.OK, $$"""{"reservations":[{"memberId":"{{Anna}}"}],"waitlistEntries":[{"memberId":"{{Bo}}","position":1}]}""");
        await using ServiceProvider services = Services(gateway);

        // Act
        ParticipantsResponse answer = await services.GetRequiredService<IBookingClient>().GetParticipantsAsync(ClassSessionId, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(gateway.Uris, Is.EqualTo(new[] { new Uri($"https://gateway.test/api/booking/class-sessions/{ClassSessionId}/participants") }));
            Assert.That(answer.Reservations.Single().MemberId, Is.EqualTo(Anna));
            Assert.That(answer.WaitlistEntries.Single(), Is.EqualTo(new ParticipantWaitlistEntryResponse(Bo, 1)));
        });
    }

    [TestCase(HttpStatusCode.InternalServerError, "{}")]
    [TestCase(HttpStatusCode.NotFound, "{}")]
    [TestCase(HttpStatusCode.OK, "not json")]
    [TestCase(HttpStatusCode.OK, "{}")]
    public async Task GetParticipantsAsync_OnAnythingElse_ThrowsBookingUnavailable(HttpStatusCode status, string body)
    {
        // Arrange
        using var gateway = new RecordingGateway(status, body);
        await using ServiceProvider services = Services(gateway);
        IBookingClient booking = services.GetRequiredService<IBookingClient>();

        // Act & Assert
        await Assert.ThatAsync(() => booking.GetParticipantsAsync(ClassSessionId, CancellationToken.None), Throws.TypeOf<BookingUnavailableException>()).ConfigureAwait(false);
    }

    [Test]
    public async Task GetNamesAsync_AsksForAllTheNamesInOneCall()
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.OK, $$"""[{"memberId":"{{Anna}}","name":"Anna Holm"}]""");
        await using ServiceProvider services = Services(gateway);

        // Act: an id given twice is asked for once
        IReadOnlyDictionary<Guid, string> names = await Membership(services).GetNamesAsync([Anna, Bo, Anna], CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(gateway.Uris, Is.EqualTo(new[] { new Uri($"https://gateway.test/api/membership/members/names?memberId={Anna}&memberId={Bo}") }));
            Assert.That(names, Is.EqualTo(new Dictionary<Guid, string> { [Anna] = "Anna Holm" }));
        });
    }

    [Test]
    public async Task GetNamesAsync_WithoutMembers_AsksNothing()
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.OK, "[]");
        await using ServiceProvider services = Services(gateway);

        // Act
        IReadOnlyDictionary<Guid, string> names = await Membership(services).GetNamesAsync([], CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(names, Is.Empty);
        Assert.That(gateway.Uris, Is.Empty);
    }

    [Test]
    public async Task GetNamesAsync_ForMoreThan50Members_SplitsTheCalls_SoTheAddressStaysShort()
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.OK, "[]");
        await using ServiceProvider services = Services(gateway);
        var members = Enumerable.Range(0, 51).Select(_ => Guid.NewGuid()).ToList();

        // Act
        await Membership(services).GetNamesAsync(members, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(gateway.Uris, Has.Count.EqualTo(2));
    }

    [TestCase(HttpStatusCode.InternalServerError, "[]")]
    [TestCase(HttpStatusCode.OK, "not json")]
    [TestCase(HttpStatusCode.OK, "null")]
    public async Task GetNamesAsync_OnAnythingElse_ThrowsMembershipUnavailable(HttpStatusCode status, string body)
    {
        // Arrange
        using var gateway = new RecordingGateway(status, body);
        await using ServiceProvider services = Services(gateway);
        IMembershipClient membership = Membership(services);

        // Act & Assert
        await Assert.ThatAsync(() => membership.GetNamesAsync([Anna], CancellationToken.None), Throws.TypeOf<MembershipUnavailableException>()).ConfigureAwait(false);
    }

    [Test]
    public async Task JoinAsync_SendsTheName()
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.Created, $$"""{"memberId":"{{Anna}}","membershipStatus":"Active","isActive":true}""");
        await using ServiceProvider services = Services(gateway);

        // Act
        await Membership(services).JoinAsync("fresh.token.signature", "Anna Holm", CancellationToken.None).ConfigureAwait(false);

        // Assert
        using var body = JsonDocument.Parse(gateway.Body ?? "{}");
        Assert.That(body.RootElement.GetProperty("name").GetString(), Is.EqualTo("Anna Holm"));
    }

    private static IMembershipClient Membership(ServiceProvider services)
    {
        return services.GetRequiredService<IMembershipClient>();
    }

    private static ServiceProvider Services(RecordingGateway gateway)
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal) { [IdentityClient.BaseUrlConfigurationKey] = "https://gateway.test" })
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton(configuration);
        services.AddHttpContextAccessor();
        services.AddBookingClient();
        services.AddMembershipClient();
        services.ConfigureHttpClientDefaults(client => client.ConfigurePrimaryHttpMessageHandler(() => gateway));
        return services.BuildServiceProvider();
    }
}
