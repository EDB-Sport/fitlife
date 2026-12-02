using System.Net.Http.Json;
using BookingService.Api;
using BookingService.Domain;
using Microsoft.Extensions.Time.Testing;

namespace BookingService.IntegrationTests.ClassSessions;

/// <summary>The class schedule filtered on class type, alone and with a centre, stored in MongoDB (#1030).</summary>
public sealed class ClassScheduleFilterApiTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);
    private string _database = "";

    [SetUp]
    public void UseAFreshDatabase()
    {
        _database = $"booking-{Guid.NewGuid():N}";
    }

    [Test]
    public async Task GetClassSessions_ForAClassType_ListsOnlyItsClassSessions()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        ClassSession yoga = ClassSessionAt(Guid.NewGuid());
        await factory.AddAsync(yoga).ConfigureAwait(false);
        await factory.AddAsync(ClassSessionAt(Guid.NewGuid())).ConfigureAwait(false);
        using HttpClient client = factory.CreateClient();

        // Act
        ClassSessionResponse[]? classSessions = await client.GetFromJsonAsync<ClassSessionResponse[]>(new Uri($"/class-sessions?classTypeId={yoga.ClassTypeId}", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(classSessions?.Select(classSession => classSession.Id), Is.EqualTo(new[] { yoga.Id }));
    }

    [Test]
    public async Task GetClassSessions_ForACentreAndAClassType_ListsOnlyTheClassSessionsOfBoth()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        var centerId = Guid.NewGuid();
        var classTypeId = Guid.NewGuid();
        ClassSession both = ClassSessionAt(centerId, classTypeId);
        await factory.AddAsync(both).ConfigureAwait(false);
        await factory.AddAsync(ClassSessionAt(centerId)).ConfigureAwait(false);
        await factory.AddAsync(ClassSessionAt(Guid.NewGuid(), classTypeId)).ConfigureAwait(false);
        using HttpClient client = factory.CreateClient();

        // Act
        ClassSessionResponse[]? classSessions = await client.GetFromJsonAsync<ClassSessionResponse[]>(new Uri($"/class-sessions?centerId={centerId}&classTypeId={classTypeId}", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(classSessions?.Select(classSession => classSession.Id), Is.EqualTo(new[] { both.Id }));
    }

    [Test]
    public async Task GetClassSessions_ForAnUnknownClassType_ReturnsAnEmptyList()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        await factory.AddAsync(ClassSessionAt(Guid.NewGuid())).ConfigureAwait(false);
        using HttpClient client = factory.CreateClient();

        // Act
        ClassSessionResponse[]? classSessions = await client.GetFromJsonAsync<ClassSessionResponse[]>(new Uri($"/class-sessions?classTypeId={Guid.NewGuid()}", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(classSessions, Is.Empty);
    }

    private static ClassSession ClassSessionAt(Guid centerId, Guid? classTypeId = null)
    {
        return new ClassSession(Guid.NewGuid(), new Capacity(2), Now.AddDays(1), new ClassSessionDetails(centerId, classTypeId ?? Guid.NewGuid(), new Instructor("Mette"), TimeSpan.FromMinutes(60)));
    }

    private BookingApiFactory Factory()
    {
        return new BookingApiFactory(MongoDbContainerSetUp.ConnectionString, _database, new FakeTimeProvider(Now));
    }
}
