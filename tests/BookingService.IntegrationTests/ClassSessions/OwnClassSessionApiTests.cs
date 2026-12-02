using System.Net;
using BookingService.Domain;
using FitLife.Authentication;

namespace BookingService.IntegrationTests.ClassSessions;

/// <summary>A Træner changes only their own class sessions and leads one at a time; an Admin changes all of them (#1143).</summary>
public sealed class OwnClassSessionApiTests
{
    [TestCase("start")]
    [TestCase("capacity")]
    [TestCase("cancellation")]
    public async Task Change_ByAnotherTraener_Returns403NotYourClassSession(string change)
    {
        // Arrange
        using BookingApiFactory factory = InstructorTestData.Factory();
        ClassSession classSession = await InstructorTestData.StoredAsync(factory, Guid.NewGuid(), InstructorTestData.Start).ConfigureAwait(false);
        using HttpClient client = InstructorTestData.ClientOf(factory, Guid.NewGuid());

        // Act
        using HttpResponseMessage response = await InstructorTestData.ChangeAsync(client, change, classSession.Id).ConfigureAwait(false);

        // Assert
        (HttpStatusCode, string?) problem = await InstructorTestData.StatusAndCodeAsync(response).ConfigureAwait(false);
        Assert.That(problem, Is.EqualTo((HttpStatusCode.Forbidden, "NotYourClassSession")));
    }

    [TestCase("start", FitLifeRoles.Traener)]
    [TestCase("capacity", FitLifeRoles.Traener)]
    [TestCase("cancellation", FitLifeRoles.Traener)]
    [TestCase("start", FitLifeRoles.Admin)]
    [TestCase("capacity", FitLifeRoles.Admin)]
    [TestCase("cancellation", FitLifeRoles.Admin)]
    public async Task Change_ByTheInstructorOrAnAdmin_ReturnsNoContent(string change, string role)
    {
        // Arrange: the Admin is somebody else than the instructor
        using BookingApiFactory factory = InstructorTestData.Factory();
        var traener = Guid.NewGuid();
        Guid asking = traener;
        if (string.Equals(role, FitLifeRoles.Admin, StringComparison.Ordinal))
        {
            asking = Guid.NewGuid();
        }

        ClassSession classSession = await InstructorTestData.StoredAsync(factory, traener, InstructorTestData.Start).ConfigureAwait(false);
        using HttpClient client = InstructorTestData.ClientOf(factory, asking, role);

        // Act
        using HttpResponseMessage response = await InstructorTestData.ChangeAsync(client, change, classSession.Id).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
    }

    [TestCase(30, HttpStatusCode.Conflict)]
    [TestCase(60, HttpStatusCode.NoContent)] // back to back
    public async Task Move_OntoTheInstructorsOtherClassSession_Returns409InstructorBusy(int minutesAfterTheOther, HttpStatusCode expected)
    {
        // Arrange
        using BookingApiFactory factory = InstructorTestData.Factory();
        var traener = Guid.NewGuid();
        ClassSession classSession = await InstructorTestData.StoredAsync(factory, traener, InstructorTestData.Start).ConfigureAwait(false);
        ClassSession other = await InstructorTestData.StoredAsync(factory, traener, InstructorTestData.Start.AddDays(1)).ConfigureAwait(false);
        using HttpClient client = InstructorTestData.ClientOf(factory, traener);

        // Act
        using HttpResponseMessage response = await InstructorTestData.MoveAsync(client, classSession.Id, other.StartTime.AddMinutes(minutesAfterTheOther)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(expected));
    }

    [Test]
    public async Task Move_OntoItsOwnTime_IsNotBusy()
    {
        // Arrange: 30 minutes later, so it overlaps only itself
        using BookingApiFactory factory = InstructorTestData.Factory();
        var traener = Guid.NewGuid();
        ClassSession classSession = await InstructorTestData.StoredAsync(factory, traener, InstructorTestData.Start).ConfigureAwait(false);
        using HttpClient client = InstructorTestData.ClientOf(factory, traener);

        // Act
        using HttpResponseMessage response = await InstructorTestData.MoveAsync(client, classSession.Id, InstructorTestData.Start.AddMinutes(30)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
    }
}
