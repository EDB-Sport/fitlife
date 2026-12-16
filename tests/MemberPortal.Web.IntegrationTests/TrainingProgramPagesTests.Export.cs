using System.Net;
using System.Text;
using FitLife.Authentication;
using MemberPortal.Web.Clients.Training;
using NUnit.Framework;

namespace MemberPortal.Web.IntegrationTests;

/// <summary>
/// <c>/mine-pt-forloeb/eksport</c> through the real pipeline (#1114): the logged-in member downloads Training's export of their
/// træningsdata and helbredsdata as a file; anyone else gets none.
/// </summary>
public sealed partial class TrainingProgramPagesTests
{
    private const string ExportRoute = "/mine-pt-forloeb/eksport";

    [Test]
    public async Task Export_AsAMember_IsTrainingsExportAsAJsonFile()
    {
        // Arrange
        const string json = """{"memberId":"11111111-1111-4111-8111-111111111111","trainingPrograms":[]}""";
        _factory.Training.Export = Encoding.UTF8.GetBytes(json);
        using HttpResponseMessage logIn = await LogInAsync(FitLifeRoles.Medlem).ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await _client.GetAsync(new Uri(ExportRoute, UriKind.Relative)).ConfigureAwait(false);

        // Assert
        string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/json"));
            Assert.That(response.Content.Headers.ContentDisposition?.DispositionType, Is.EqualTo("attachment"));
            Assert.That(response.Content.Headers.ContentDisposition?.FileName, Is.EqualTo("fitlife-traeningsdata.json"));
            Assert.That(body, Is.EqualTo(json));
        });
    }

    [Test]
    public async Task Export_WhenTrainingIsUnavailable_SendsTheMemberBackToThePageWithTheSentence()
    {
        // Arrange
        _factory.Training.ExportFailure = new TrainingUnavailableException("down");
        using HttpResponseMessage logIn = await LogInAsync(FitLifeRoles.Medlem).ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await _client.GetAsync(new Uri(ExportRoute, UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo("/mine-pt-forloeb?eksport=fejl"));
        });
    }

    [Test]
    public async Task Export_AsATraener_RedirectsToIngenAdgang()
    {
        // Arrange
        using HttpResponseMessage logIn = await LogInAsync(FitLifeRoles.Traener).ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await _client.GetAsync(new Uri(ExportRoute, UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(response.Headers.Location?.AbsolutePath, Is.EqualTo("/ingen-adgang"));
            Assert.That(_factory.Training.Calls, Is.Zero);
        });
    }

    [Test]
    public async Task Export_NotLoggedIn_RedirectsToLogIn()
    {
        // Act
        using HttpResponseMessage response = await _client.GetAsync(new Uri(ExportRoute, UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(response.Headers.Location?.AbsolutePath, Is.EqualTo("/log-ind"));
        });
    }
}
