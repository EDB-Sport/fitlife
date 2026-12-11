using System.Net;
using System.Net.Http.Json;
using BookingService.Api;
using BookingService.Domain;
using Microsoft.Extensions.Time.Testing;

namespace BookingService.IntegrationTests.ClassSessions;

/// <summary>The class schedule answers a window of days: today and the next 27 without a window, or the days the caller asks for (#1205).</summary>
public sealed class ClassScheduleWindowApiTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);
    private string _database = "";

    [SetUp]
    public void UseAFreshDatabase()
    {
        _database = $"booking-{Guid.NewGuid():N}";
    }

    [Test]
    public async Task GetClassSessions_WithoutAWindow_ListsTodayAndTheNext27Days()
    {
        // Arrange: today, in 10 days and in 40 days
        using BookingApiFactory factory = Factory();
        ClassSession today = ClassSessionAt(Now.AddHours(5));
        ClassSession inTenDays = ClassSessionAt(Now.AddDays(10));
        await factory.AddAsync(today).ConfigureAwait(false);
        await factory.AddAsync(inTenDays).ConfigureAwait(false);
        await factory.AddAsync(ClassSessionAt(Now.AddDays(40))).ConfigureAwait(false);
        using HttpClient client = factory.CreateClient();

        // Act
        ClassSessionResponse[]? classSessions = await client.GetFromJsonAsync<ClassSessionResponse[]>(new Uri("/class-sessions", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(classSessions?.Select(classSession => classSession.Id), Is.EqualTo(new[] { today.Id, inTenDays.Id }));
    }

    [Test]
    public async Task GetClassSessions_OnTheTwentySeventhDay_ListsItAndLeavesOutTheTwentyEighth()
    {
        // Arrange: the default window is today and the next 27 days, the reservation window
        using BookingApiFactory factory = Factory();
        ClassSession lastDay = ClassSessionAt(Now.AddDays(27));
        await factory.AddAsync(lastDay).ConfigureAwait(false);
        await factory.AddAsync(ClassSessionAt(Now.AddDays(28))).ConfigureAwait(false);
        using HttpClient client = factory.CreateClient();

        // Act
        ClassSessionResponse[]? classSessions = await client.GetFromJsonAsync<ClassSessionResponse[]>(new Uri("/class-sessions", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(classSessions?.Select(classSession => classSession.Id), Is.EqualTo(new[] { lastDay.Id }));
    }

    [Test]
    public async Task GetClassSessions_WithFromAndTo_ListsTheClassSessionsOfThoseDaysAndNoOthers()
    {
        // Arrange: the Danish days from the 4th to the 6th of December, both included (#1296): 23:30 UTC on 3 Dec is already
        // the 4th in Denmark, 22:30 UTC on the 6th is still the 6th, and 23:30 UTC on the 6th is the 7th
        using BookingApiFactory factory = Factory();
        ClassSession firstDay = ClassSessionAt(new DateTimeOffset(2026, 12, 3, 23, 30, 0, TimeSpan.Zero));
        ClassSession lastDay = ClassSessionAt(new DateTimeOffset(2026, 12, 6, 22, 30, 0, TimeSpan.Zero));
        await factory.AddAsync(firstDay).ConfigureAwait(false);
        await factory.AddAsync(lastDay).ConfigureAwait(false);
        await factory.AddAsync(ClassSessionAt(new DateTimeOffset(2026, 12, 3, 17, 0, 0, TimeSpan.Zero))).ConfigureAwait(false);
        await factory.AddAsync(ClassSessionAt(new DateTimeOffset(2026, 12, 6, 23, 30, 0, TimeSpan.Zero))).ConfigureAwait(false);
        using HttpClient client = factory.CreateClient();

        // Act
        ClassSessionResponse[]? classSessions = await client.GetFromJsonAsync<ClassSessionResponse[]>(new Uri("/class-sessions?from=2026-12-04&to=2026-12-06", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(classSessions?.Select(classSession => classSession.Id), Is.EqualTo(new[] { firstDay.Id, lastDay.Id }));
    }

    [Test]
    public async Task GetClassSessions_WithAWindowOf62Days_AnswersIt()
    {
        // Arrange: 62 days are the longest window; a class session on its last day is in
        using BookingApiFactory factory = Factory();
        ClassSession lastDay = ClassSessionAt(new DateTimeOffset(2027, 1, 31, 18, 0, 0, TimeSpan.Zero));
        await factory.AddAsync(lastDay).ConfigureAwait(false);
        using HttpClient client = factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.GetAsync(new Uri("/class-sessions?from=2026-12-01&to=2027-01-31", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        ClassSessionResponse[]? classSessions = await response.Content.ReadFromJsonAsync<ClassSessionResponse[]>().ConfigureAwait(false);
        Assert.That(classSessions?.Select(classSession => classSession.Id), Is.EqualTo(new[] { lastDay.Id }));
    }

    [Test]
    public async Task GetClassSessions_WhenToIsBeforeFrom_Returns400WithAWindowEndsBeforeStartCode()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        using HttpClient client = factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.GetAsync(new Uri("/class-sessions?from=2026-12-10&to=2026-12-09", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await CodeOfAsync(response).ConfigureAwait(false), Is.EqualTo("WindowEndsBeforeStart"));
    }

    [Test]
    public async Task GetClassSessions_WhenTheWindowIsLongerThan62Days_Returns400WithAWindowTooLongCode()
    {
        // Arrange: 63 days, the 1st of December to the 1st of February
        using BookingApiFactory factory = Factory();
        using HttpClient client = factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.GetAsync(new Uri("/class-sessions?from=2026-12-01&to=2027-02-01", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await CodeOfAsync(response).ConfigureAwait(false), Is.EqualTo("WindowTooLong"));
    }

    [Test]
    public async Task GetClassSessions_TodayBeforeNow_IsLeftOut()
    {
        // Arrange: the class schedule is of what is upcoming, also inside the window
        using BookingApiFactory factory = Factory();
        ClassSession laterToday = ClassSessionAt(Now.AddHours(5));
        await factory.AddAsync(ClassSessionAt(Now.AddHours(-3))).ConfigureAwait(false);
        await factory.AddAsync(laterToday).ConfigureAwait(false);
        using HttpClient client = factory.CreateClient();

        // Act
        ClassSessionResponse[]? classSessions = await client.GetFromJsonAsync<ClassSessionResponse[]>(new Uri("/class-sessions", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(classSessions?.Select(classSession => classSession.Id), Is.EqualTo(new[] { laterToday.Id }));
    }

    private static ClassSession ClassSessionAt(DateTimeOffset startTime)
    {
        return new ClassSession(Guid.NewGuid(), new Capacity(2), startTime, new ClassSessionDetails(Guid.NewGuid(), Guid.NewGuid(), new Instructor("Mette"), TimeSpan.FromMinutes(60)));
    }

    private static async Task<string?> CodeOfAsync(HttpResponseMessage response)
    {
        using var problem = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        return problem.RootElement.GetProperty("code").GetString();
    }

    private BookingApiFactory Factory()
    {
        return new BookingApiFactory(MongoDbContainerSetUp.ConnectionString, _database, new FakeTimeProvider(Now));
    }
}
