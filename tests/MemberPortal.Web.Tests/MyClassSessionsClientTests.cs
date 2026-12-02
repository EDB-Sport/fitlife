using System.Net;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Clients.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>The portal's calls for a Træner's own class sessions (#1143): the list, and the refusals with a code.</summary>
public sealed class MyClassSessionsClientTests
{
    private static readonly Guid Anna = new("11111111-1111-4111-8111-111111111111");
    private static readonly Guid SessionId = new("0b6f5f7e-2f0c-4b8e-9a51-6d2f4c1e7a90");
    private static readonly ScheduleClassSessionRequest Request = new(Guid.NewGuid(), Guid.NewGuid(), "Louise", new DateTimeOffset(2026, 12, 10, 18, 0, 0, TimeSpan.Zero), 45, 16);

    private static readonly string Mine = $$"""
        [{"classSession":{"id":"{{SessionId}}","centerId":"{{Anna}}","centerName":"FitLife Aarhus","classTypeId":"{{Anna}}","classTypeName":"Spinning",
        "instructorName":"Louise","startTime":"2026-12-03T09:00:00+00:00","durationMinutes":60,"capacity":20,"freeSeats":19,"isCancelled":false,"instructorAccountId":"louise"},
        "participants":{"reservations":[{"memberId":"{{Anna}}"}],"waitlistEntries":[]} }]
        """;

    [Test]
    public async Task GetMyClassSessionsAsync_ReadsTheClassSessionsAndWhoIsOnThem()
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.OK, Mine);
        await using ServiceProvider services = Services(gateway);

        // Act
        IReadOnlyList<MyClassSessionResponse> answer = await services.GetRequiredService<IMyClassSessionsClient>().GetMyClassSessionsAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(gateway.Uris, Is.EqualTo(new[] { new Uri("https://gateway.test/api/booking/class-sessions/mine") }));
            Assert.That(answer.Single().ClassSession.Id, Is.EqualTo(SessionId));
            Assert.That(answer.Single().ClassSession.InstructorAccountId, Is.EqualTo("louise"));
            Assert.That(answer.Single().Participants.Reservations.Single().MemberId, Is.EqualTo(Anna));
        });
    }

    [TestCase(HttpStatusCode.Forbidden, "{}")]
    [TestCase(HttpStatusCode.InternalServerError, "{}")]
    [TestCase(HttpStatusCode.OK, "not json")]
    [TestCase(HttpStatusCode.OK, "null")]
    [TestCase(HttpStatusCode.OK, "[{}]")]
    public async Task GetMyClassSessionsAsync_OnAnythingElse_ThrowsBookingUnavailable(HttpStatusCode status, string body)
    {
        // Arrange
        using var gateway = new RecordingGateway(status, body);
        await using ServiceProvider services = Services(gateway);
        IMyClassSessionsClient mine = services.GetRequiredService<IMyClassSessionsClient>();

        // Act & Assert
        await Assert.ThatAsync(() => mine.GetMyClassSessionsAsync(CancellationToken.None), Throws.TypeOf<BookingUnavailableException>()).ConfigureAwait(false);
    }

    [Test]
    public async Task ScheduleClassSessionAsync_On409_GivesTheCode()
    {
        // Arrange
        using var gateway = new RecordingGateway(HttpStatusCode.Conflict, """{"title":"Busy","code":"InstructorBusy"}""");
        await using ServiceProvider services = Services(gateway);

        // Act
        ClientResult<int?> answer = await services.GetRequiredService<IBookingClient>().ScheduleClassSessionAsync(Request with { InstructorAccountId = "louise" }, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(answer, Is.EqualTo(ClientResult.Problem<int?>(HttpStatusCode.Conflict, "InstructorBusy")));
            Assert.That(gateway.Body, Does.Contain("\"instructorAccountId\":\"louise\""));
        });
    }

    [Test]
    public async Task CancelClassSessionAsync_On403WithACode_GivesTheCode()
    {
        // Arrange: another Træner leads it
        using var gateway = new RecordingGateway(HttpStatusCode.Forbidden, """{"title":"Not yours","code":"NotYourClassSession"}""");
        await using ServiceProvider services = Services(gateway);

        // Act
        ClientResult<int?> answer = await services.GetRequiredService<IBookingClient>().CancelClassSessionAsync(SessionId, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(answer, Is.EqualTo(ClientResult.Problem<int?>(HttpStatusCode.Forbidden, "NotYourClassSession")));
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
