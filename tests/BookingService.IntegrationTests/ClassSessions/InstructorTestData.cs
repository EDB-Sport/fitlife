using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BookingService.Api;
using BookingService.Domain;
using FitLife.Authentication;
using Microsoft.Extensions.Time.Testing;

namespace BookingService.IntegrationTests.ClassSessions;

/// <summary>What the tests of a Træner's own class sessions share (#1143).</summary>
internal static class InstructorTestData
{
    public static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    public static readonly DateTimeOffset Start = Now.AddDays(1);

    /// <summary>A class session of 60 minutes with two seats, led by the account, or by nobody's.</summary>
    public static async Task<ClassSession> StoredAsync(BookingApiFactory factory, Guid? instructorAccountId, DateTimeOffset start)
    {
        var details = new ClassSessionDetails(Guid.NewGuid(), Guid.NewGuid(), new Instructor("Mette", instructorAccountId?.ToString()), TimeSpan.FromMinutes(60));
        var classSession = new ClassSession(Guid.NewGuid(), new Capacity(2), start, details);
        await factory.AddAsync(classSession).ConfigureAwait(false);
        return classSession;
    }

    public static HttpClient ClientOf(BookingApiFactory factory, Guid accountId, string role = FitLifeRoles.Traener)
    {
        HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestTokens.For(accountId, role));
        return client;
    }

    /// <summary>The three changes to a class session, by name.</summary>
    public static Task<HttpResponseMessage> ChangeAsync(HttpClient client, string change, Guid classSessionId)
    {
        switch (change)
        {
            case "start":
                return MoveAsync(client, classSessionId, Start.AddDays(1));
            case "capacity":
                return client.PutAsJsonAsync(new Uri($"/class-sessions/{classSessionId}/capacity", UriKind.Relative), new ChangeCapacityRequest(5));
            default:
                return client.PostAsync(new Uri($"/class-sessions/{classSessionId}/cancellation", UriKind.Relative), content: null);
        }
    }

    public static Task<HttpResponseMessage> MoveAsync(HttpClient client, Guid classSessionId, DateTimeOffset start)
    {
        return client.PutAsJsonAsync(new Uri($"/class-sessions/{classSessionId}/start", UriKind.Relative), new ChangeStartRequest(start));
    }

    /// <summary>The status code and the problem details' <c>code</c>, which a client switches on.</summary>
    public static async Task<(HttpStatusCode Status, string? Code)> StatusAndCodeAsync(HttpResponseMessage response)
    {
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        return (response.StatusCode, problem.RootElement.GetProperty("code").GetString());
    }

    public static BookingApiFactory Factory(bool seed = false)
    {
        return new BookingApiFactory(MongoDbContainerSetUp.ConnectionString, $"booking-{Guid.NewGuid():N}", new FakeTimeProvider(Now), seed);
    }
}
