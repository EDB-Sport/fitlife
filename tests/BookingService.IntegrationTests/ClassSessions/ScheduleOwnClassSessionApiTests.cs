using System.Net;
using System.Net.Http.Json;
using BookingService.Api;
using BookingService.Domain;
using FitLife.Authentication;
using Microsoft.Extensions.Time.Testing;

namespace BookingService.IntegrationTests.ClassSessions;

/// <summary>Who leads a class session that is scheduled, and that a Træner leads one at a time (#1143).</summary>
public sealed class ScheduleOwnClassSessionApiTests
{
    private static readonly Uri ClassSessions = new("/class-sessions", UriKind.Relative);

    [Test]
    public async Task Schedule_ByATraener_IsLedByTheTokensAccount()
    {
        // Arrange
        using BookingApiFactory factory = InstructorTestData.Factory(seed: true);
        var traener = Guid.NewGuid();
        using HttpClient client = InstructorTestData.ClientOf(factory, traener);

        // Act
        ScheduleClassSessionRequest request = await RequestAsync(factory, client).ConfigureAwait(false);
        using HttpResponseMessage response = await client.PostAsJsonAsync(ClassSessions, request).ConfigureAwait(false);

        // Assert
        ClassSessionResponse? scheduled = await response.Content.ReadFromJsonAsync<ClassSessionResponse>().ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(scheduled?.InstructorAccountId, Is.EqualTo(traener.ToString()));
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Schedule_ByAnAdmin_IsLedByTheChosenAccountOrNobodys(bool chooses)
    {
        // Arrange
        using BookingApiFactory factory = InstructorTestData.Factory(seed: true);
        string? chosen = null;
        if (chooses)
        {
            chosen = Guid.NewGuid().ToString();
        }

        using HttpClient client = InstructorTestData.ClientOf(factory, Guid.NewGuid(), FitLifeRoles.Admin);
        ScheduleClassSessionRequest request = await RequestAsync(factory, client).ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await client.PostAsJsonAsync(ClassSessions, request with { InstructorAccountId = chosen }).ConfigureAwait(false);

        // Assert
        ClassSessionResponse? scheduled = await response.Content.ReadFromJsonAsync<ClassSessionResponse>().ConfigureAwait(false);
        Assert.That(scheduled?.InstructorAccountId, Is.EqualTo(chosen));
    }

    [Test]
    public async Task Schedule_ByATraenerForAnotherAccount_Returns403NotYourClassSession()
    {
        // Arrange
        using BookingApiFactory factory = InstructorTestData.Factory(seed: true);
        using HttpClient client = InstructorTestData.ClientOf(factory, Guid.NewGuid());
        ScheduleClassSessionRequest request = await RequestAsync(factory, client).ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await client.PostAsJsonAsync(ClassSessions, request with { InstructorAccountId = Guid.NewGuid().ToString() }).ConfigureAwait(false);

        // Assert
        (HttpStatusCode, string?) problem = await InstructorTestData.StatusAndCodeAsync(response).ConfigureAwait(false);
        Assert.That(problem, Is.EqualTo((HttpStatusCode.Forbidden, "NotYourClassSession")));
    }

    [Test]
    public async Task Schedule_OntoTheTraenersOwnClassSession_Returns409InstructorBusy()
    {
        // Arrange
        using BookingApiFactory factory = InstructorTestData.Factory(seed: true);
        var traener = Guid.NewGuid();
        await InstructorTestData.StoredAsync(factory, traener, InstructorTestData.Start.AddMinutes(-30)).ConfigureAwait(false);
        using HttpClient client = InstructorTestData.ClientOf(factory, traener);
        ScheduleClassSessionRequest request = await RequestAsync(factory, client).ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await client.PostAsJsonAsync(ClassSessions, request).ConfigureAwait(false);

        // Assert
        (HttpStatusCode, string?) problem = await InstructorTestData.StatusAndCodeAsync(response).ConfigureAwait(false);
        Assert.That(problem, Is.EqualTo((HttpStatusCode.Conflict, "InstructorBusy")));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Schedule_OntoACancelledOrAnotherTraenersClassSession_IsScheduled(bool ownButCancelled)
    {
        // Arrange
        using BookingApiFactory factory = InstructorTestData.Factory(seed: true);
        var traener = Guid.NewGuid();
        if (ownButCancelled)
        {
            var details = new ClassSessionDetails(Guid.NewGuid(), Guid.NewGuid(), new Instructor("Mette", traener.ToString()), TimeSpan.FromMinutes(60));
            var cancelled = new ClassSession(Guid.NewGuid(), new Capacity(2), InstructorTestData.Start, details);
            cancelled.Cancel(new FakeTimeProvider(InstructorTestData.Now));
            await factory.AddAsync(cancelled).ConfigureAwait(false);
        }
        else
        {
            await InstructorTestData.StoredAsync(factory, Guid.NewGuid(), InstructorTestData.Start).ConfigureAwait(false);
        }

        using HttpClient client = InstructorTestData.ClientOf(factory, traener);
        ScheduleClassSessionRequest request = await RequestAsync(factory, client).ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await client.PostAsJsonAsync(ClassSessions, request).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
    }

    // A centre and a class type from the demo data
    private static async Task<ScheduleClassSessionRequest> RequestAsync(BookingApiFactory factory, HttpClient client)
    {
        await factory.SeedFinishedAsync().ConfigureAwait(false);
        ClassSessionResponse[] schedule = await client.GetFromJsonAsync<ClassSessionResponse[]>(ClassSessions).ConfigureAwait(false) ?? [];
        ClassSessionResponse any = schedule.First(classSession => classSession.CenterName.Length > 0);
        return new ScheduleClassSessionRequest(any.CenterId, any.ClassTypeId, "Mette", InstructorTestData.Start, 60, 10);
    }
}
