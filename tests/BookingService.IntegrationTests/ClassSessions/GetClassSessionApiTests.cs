using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BookingService.Api;
using BookingService.Domain;
using Microsoft.Extensions.Time.Testing;

namespace BookingService.IntegrationTests.ClassSessions;

/// <summary>
/// One class session by its id with <c>GET /class-sessions/{id}</c> (#1293), open as the class schedule. The MCP server's
/// confirmation step names the class session with it.
/// </summary>
public sealed class GetClassSessionApiTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task GetClassSession_WithoutAToken_ReturnsTheClassSession()
    {
        // Arrange: two months ahead, outside the class schedule's window
        using BookingApiFactory factory = Factory();
        var classSession = new ClassSession(
            Guid.NewGuid(), new Capacity(3), Now.AddDays(60), new ClassSessionDetails(Guid.NewGuid(), Guid.NewGuid(), new Instructor("Mette"), TimeSpan.FromMinutes(45)));
        await factory.AddAsync(classSession).ConfigureAwait(false);
        using HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = null;

        // Act
        using HttpResponseMessage response = await client.GetAsync(new Uri($"/class-sessions/{classSession.Id}", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        ClassSessionResponse? body = await response.Content.ReadFromJsonAsync<ClassSessionResponse>().ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(body?.Id, Is.EqualTo(classSession.Id));
            Assert.That(body?.StartTime, Is.EqualTo(classSession.StartTime));
            Assert.That(body?.FreeSeats, Is.EqualTo(3));
        });
    }

    [Test]
    public async Task GetClassSession_OfAnUnknownClassSession_Returns404ClassSessionNotFound()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        using HttpClient client = factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.GetAsync(new Uri($"/class-sessions/{Guid.NewGuid()}", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(problem.RootElement.GetProperty("code").GetString(), Is.EqualTo("ClassSessionNotFound"));
        });
    }

    private static BookingApiFactory Factory()
    {
        return new BookingApiFactory(MongoDbContainerSetUp.ConnectionString, $"booking-{Guid.NewGuid():N}", new FakeTimeProvider(Now));
    }
}
