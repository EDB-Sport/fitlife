using System.Net;
using System.Net.Http.Json;
using BookingService.Api;
using BookingService.Application;
using BookingService.Domain;
using FitLife.Authentication;

namespace BookingService.IntegrationTests.ClassSessions;

/// <summary>Personal training over HTTP (#1144): a Træner opens a time, one member reserves it, and nobody waits for it.</summary>
public sealed class PersonalTrainingApiTests
{
    private static readonly Uri ClassSessions = new("/class-sessions", UriKind.Relative);

    [Test]
    public async Task Schedule_ByATraener_IsInTheScheduleAsPersonalTrainingWithItsName()
    {
        // Arrange
        using BookingApiFactory factory = InstructorTestData.Factory(seed: true);
        using HttpClient client = InstructorTestData.ClientOf(factory, Guid.NewGuid());
        ScheduleClassSessionRequest request = await RequestAsync(factory, client).ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await client.PostAsJsonAsync(ClassSessions, request).ConfigureAwait(false);

        // Assert
        ClassSessionResponse[] schedule = await ScheduleAsync(client).ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(schedule.Where(classSession => classSession.IsPersonalTraining).Select(classSession => classSession.ClassTypeName), Is.EqualTo<string[]>(["Personlig træning"]));
        });
    }

    [TestCase(60, 1)]
    [TestCase(30, 2)]
    public async Task Schedule_WithoutItsShape_Returns400PersonalTrainingShape(int minutes, int seats)
    {
        // Arrange
        using BookingApiFactory factory = InstructorTestData.Factory(seed: true);
        using HttpClient client = InstructorTestData.ClientOf(factory, Guid.NewGuid());
        ScheduleClassSessionRequest request = await RequestAsync(factory, client).ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await client.PostAsJsonAsync(ClassSessions, request with { DurationMinutes = minutes, Capacity = seats }).ConfigureAwait(false);

        // Assert
        (HttpStatusCode, string?) problem = await InstructorTestData.StatusAndCodeAsync(response).ConfigureAwait(false);
        Assert.That(problem, Is.EqualTo((HttpStatusCode.BadRequest, "PersonalTrainingShape")));
    }

    [Test]
    public async Task PutCapacity_Returns409PersonalTrainingShape()
    {
        // Arrange
        using BookingApiFactory factory = InstructorTestData.Factory();
        var traener = Guid.NewGuid();
        ClassSession stored = await StoredAsync(factory, traener).ConfigureAwait(false);
        using HttpClient client = InstructorTestData.ClientOf(factory, traener);

        // Act
        using HttpResponseMessage response = await InstructorTestData.ChangeAsync(client, "capacity", stored.Id).ConfigureAwait(false);

        // Assert
        (HttpStatusCode, string?) problem = await InstructorTestData.StatusAndCodeAsync(response).ConfigureAwait(false);
        Assert.That(problem, Is.EqualTo((HttpStatusCode.Conflict, "PersonalTrainingShape")));
    }

    [Test]
    public async Task PostWaitlist_OfATakenTime_Returns409NoWaitlist()
    {
        // Arrange
        using BookingApiFactory factory = InstructorTestData.Factory();
        ClassSession stored = await StoredAsync(factory, Guid.NewGuid()).ConfigureAwait(false);
        using HttpClient client = InstructorTestData.ClientOf(factory, Guid.NewGuid(), FitLifeRoles.Medlem);
        factory.Membership.Answer = MemberLookup.Found(Guid.NewGuid(), isActive: true);
        using HttpResponseMessage reserved = await client.PostAsync(new Uri($"/class-sessions/{stored.Id}/reservations", UriKind.Relative), content: null).ConfigureAwait(false);
        factory.Membership.Answer = MemberLookup.Found(Guid.NewGuid(), isActive: true);

        // Act
        using HttpResponseMessage response = await client.PostAsync(new Uri($"/class-sessions/{stored.Id}/waitlist", UriKind.Relative), content: null).ConfigureAwait(false);

        // Assert
        (HttpStatusCode, string?) problem = await InstructorTestData.StatusAndCodeAsync(response).ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(reserved.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(problem, Is.EqualTo((HttpStatusCode.Conflict, "NoWaitlist")));
        });
    }

    [Test]
    public async Task DemoData_HasTheClassTypeButNoPersonalTraining()
    {
        // Arrange
        using BookingApiFactory factory = InstructorTestData.Factory(seed: true);
        using HttpClient client = factory.CreateClient();
        await factory.SeedFinishedAsync().ConfigureAwait(false);

        // Act
        ClassSessionResponse[] schedule = await ScheduleAsync(client).ConfigureAwait(false);

        // Assert
        Assert.That(schedule.Select(classSession => classSession.IsPersonalTraining).Distinct(), Is.EqualTo<bool[]>([false]));
    }

    private static async Task<ClassSession> StoredAsync(BookingApiFactory factory, Guid traener)
    {
        var details = new ClassSessionDetails(Guid.NewGuid(), PersonalTraining.ClassTypeId, new Instructor("Mette", traener.ToString()), TimeSpan.FromMinutes(30));
        var classSession = new ClassSession(Guid.NewGuid(), new Capacity(1), InstructorTestData.Start, details);
        await factory.AddAsync(classSession).ConfigureAwait(false);
        return classSession;
    }

    // A centre from the demo data
    private static async Task<ScheduleClassSessionRequest> RequestAsync(BookingApiFactory factory, HttpClient client)
    {
        await factory.SeedFinishedAsync().ConfigureAwait(false);
        ClassSessionResponse[] schedule = await ScheduleAsync(client).ConfigureAwait(false);
        return new ScheduleClassSessionRequest(schedule[0].CenterId, PersonalTraining.ClassTypeId, "Mette", InstructorTestData.Start, 30, 1);
    }

    private static async Task<ClassSessionResponse[]> ScheduleAsync(HttpClient client)
    {
        return await client.GetFromJsonAsync<ClassSessionResponse[]>(ClassSessions).ConfigureAwait(false) ?? [];
    }
}
