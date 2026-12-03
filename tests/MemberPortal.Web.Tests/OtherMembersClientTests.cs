using System.Net;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Clients.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>The portal's call for who else is on a class session (#1145).</summary>
public sealed class OtherMembersClientTests
{
    private static readonly Guid Anna = new("11111111-1111-4111-8111-111111111111");
    private static readonly Guid SessionId = new("0b6f5f7e-2f0c-4b8e-9a51-6d2f4c1e7a90");

    [Test]
    public async Task GetOtherMembersAsync_ReadsTheMemberIds()
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.OK, $$"""{"memberIds":["{{Anna}}"]}""");
        await using ServiceProvider services = Services(gateway);

        // Act
        IReadOnlyList<Guid> answer = await services.GetRequiredService<IOtherMembersClient>().GetOtherMembersAsync(SessionId, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(gateway.Uris, Is.EqualTo(new[] { new Uri($"https://gateway.test/api/booking/class-sessions/{SessionId}/reservations/others") }));
            Assert.That(answer, Is.EqualTo(new[] { Anna }));
        });
    }

    [TestCase(HttpStatusCode.Forbidden, "{}")]
    [TestCase(HttpStatusCode.NotFound, "{}")]
    [TestCase(HttpStatusCode.InternalServerError, "{}")]
    [TestCase(HttpStatusCode.OK, "not json")]
    [TestCase(HttpStatusCode.OK, "null")]
    [TestCase(HttpStatusCode.OK, "{}")]
    public async Task GetOtherMembersAsync_OnAnythingElse_ThrowsBookingUnavailable(HttpStatusCode status, string body)
    {
        // Arrange
        using var gateway = new RecordingGateway(status, body);
        await using ServiceProvider services = Services(gateway);
        IOtherMembersClient others = services.GetRequiredService<IOtherMembersClient>();

        // Act & Assert
        await Assert.ThatAsync(() => others.GetOtherMembersAsync(SessionId, CancellationToken.None), Throws.TypeOf<BookingUnavailableException>()).ConfigureAwait(false);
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
        services.ConfigureHttpClientDefaults(client => client.ConfigurePrimaryHttpMessageHandler(() => gateway));
        return services.BuildServiceProvider();
    }
}
