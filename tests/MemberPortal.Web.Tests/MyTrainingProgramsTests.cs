using Bunit;
using Bunit.TestDoubles;
using FitLife.Authentication;
using MemberPortal.Web.Clients.Training;
using MemberPortal.Web.Components.Pages.Training;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// <c>/mine-pt-forloeb</c>: a member sees their PT-forløb and its træningspas (#1331), with the træningsdata and helbredsdata
/// their personlige træner wrote, and a link that exports all of it as a file (#1114).
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class MyTrainingProgramsTests : BunitContext
{
    private static readonly string[] TwoSessions = ["03-12-2026 08:00", "10-12-2026 17:00"];

    private static readonly string[] SquatRow = ["Squat", "3", "8", "62,5 kg"];

    private readonly FakeTrainingClient _training = new();

    public MyTrainingProgramsTests()
    {
        Services.AddSingleton<ITrainingClient>(_training);
        BunitAuthorizationContext authorization = AddAuthorization();
        authorization.SetAuthorized("anna@fitlife.test").SetRoles(FitLifeRoles.Medlem).SetPolicies(FitLifePolicies.Medlem);
    }

    [Test]
    public void WithAProgram_ShowsWhenItStartedAndItsTrainingSessionsInOrder()
    {
        // Arrange
        _training.MyPrograms =
        [
            new TrainingProgramResponse(
                Guid.NewGuid(),
                Guid.NewGuid(),
                new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.FromHours(1)),
                [
                    new TrainingSessionResponse(Guid.NewGuid(), new DateTimeOffset(2026, 12, 3, 8, 0, 0, TimeSpan.FromHours(1))),
                    new TrainingSessionResponse(Guid.NewGuid(), new DateTimeOffset(2026, 12, 10, 17, 0, 0, TimeSpan.FromHours(1))),
                ],
                Active: true),
        ];

        // Act
        IRenderedComponent<MyTrainingPrograms> cut = Render<MyTrainingPrograms>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("h1").TextContent, Is.EqualTo("Mine PT-forløb"));
            Assert.That(cut.Find(".training-program h2").TextContent, Is.EqualTo("PT-forløb fra 01-12-2026"));
            Assert.That(cut.FindAll(".training-session time").Select(session => session.TextContent.Trim()), Is.EqualTo(TwoSessions));
        });
    }

    [Test]
    public void AProgramWithoutTrainingSessions_SaysSo()
    {
        // Arrange
        _training.MyPrograms = [new TrainingProgramResponse(Guid.NewGuid(), Guid.NewGuid(), new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.FromHours(1)), [], Active: true)];

        // Act
        IRenderedComponent<MyTrainingPrograms> cut = Render<MyTrainingPrograms>();

        // Assert
        Assert.That(cut.Find(".training-program").TextContent, Does.Contain(TrainingTexts.NoTrainingSessions));
    }

    [Test]
    public void WithoutPrograms_SaysSo()
    {
        // Act
        IRenderedComponent<MyTrainingPrograms> cut = Render<MyTrainingPrograms>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Markup, Does.Contain(TrainingTexts.NoTrainingPrograms));
            Assert.That(cut.FindAll(".training-program"), Is.Empty);
        });
    }

    [Test]
    public void WhenTrainingIsUnavailable_ShowsTheSentenceAndNoEmptyText()
    {
        // Arrange
        _training.Failure = new TrainingUnavailableException("down");

        // Act
        IRenderedComponent<MyTrainingPrograms> cut = Render<MyTrainingPrograms>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find(".alert").TextContent, Does.Contain(TrainingTexts.TrainingProgramsUnavailable));
            Assert.That(cut.Markup, Does.Not.Contain(TrainingTexts.NoTrainingPrograms));
        });
    }

    [Test]
    public void ATrainingSessionWithTrainingData_ShowsItsExercisesAndNotes()
    {
        // Arrange
        _training.MyPrograms = [AProgramWith(new TrainingData([new Exercise("Squat", 3, 8, 62.5m)], "Dybere i bunden"), null)];

        // Act
        IRenderedComponent<MyTrainingPrograms> cut = Render<MyTrainingPrograms>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find(".training-session h3").TextContent.Trim(), Is.EqualTo("03-12-2026 08:00"));
            Assert.That(cut.FindAll(".exercises tbody td").Select(cell => cell.TextContent.Trim()), Is.EqualTo(SquatRow));
            Assert.That(cut.Find(".exercises caption").TextContent, Is.EqualTo(TrainingTexts.Exercises));
            Assert.That(cut.Find(".training-notes").TextContent, Does.Contain("Dybere i bunden"));
            Assert.That(cut.FindAll(".health-data"), Is.Empty);
        });
    }

    [Test]
    public void ATrainingSessionWithHealthData_ShowsThePulseAndWeight()
    {
        // Arrange
        _training.MyPrograms = [AProgramWith(null, new HealthData(142, 81.5m))];

        // Act
        IRenderedComponent<MyTrainingPrograms> cut = Render<MyTrainingPrograms>();

        // Assert
        string health = cut.Find(".health-data").TextContent;
        Assert.Multiple(() =>
        {
            Assert.That(health, Does.Contain($"{TrainingTexts.Pulse}").And.Contain("142 slag i minuttet"));
            Assert.That(health, Does.Contain($"{TrainingTexts.Weight}").And.Contain("81,5 kg"));
            Assert.That(cut.FindAll(".exercises"), Is.Empty);
        });
    }

    [Test]
    public void ATrainingSessionWithOnlyAPulse_ShowsNoWeight()
    {
        // Arrange
        _training.MyPrograms = [AProgramWith(null, new HealthData(142, null))];

        // Act
        IRenderedComponent<MyTrainingPrograms> cut = Render<MyTrainingPrograms>();

        // Assert
        Assert.That(cut.Find(".health-data").TextContent, Does.Contain("142").And.Not.Contain(TrainingTexts.Weight));
    }

    [Test]
    public void ATrainingSessionWithoutData_SaysSo()
    {
        // Arrange
        _training.MyPrograms = [AProgramWith(null, null)];

        // Act
        IRenderedComponent<MyTrainingPrograms> cut = Render<MyTrainingPrograms>();

        // Assert
        Assert.That(cut.Find(".training-session").TextContent, Does.Contain(TrainingTexts.NoDataYet));
    }

    [Test]
    public void WithAProgram_LinksToTheExport()
    {
        // Arrange
        _training.MyPrograms = [AProgramWith(null, null)];

        // Act
        IRenderedComponent<MyTrainingPrograms> cut = Render<MyTrainingPrograms>();

        // Assert
        AngleSharp.Dom.IElement link = cut.Find("a.training-data-export");
        Assert.Multiple(() =>
        {
            Assert.That(link.GetAttribute("href"), Is.EqualTo("/mine-pt-forloeb/eksport"));
            Assert.That(link.TextContent.Trim(), Is.EqualTo(TrainingTexts.ExportLink));
        });
    }

    [Test]
    public void WithoutPrograms_HasNoExportLink()
    {
        // Act
        IRenderedComponent<MyTrainingPrograms> cut = Render<MyTrainingPrograms>();

        // Assert
        Assert.That(cut.FindAll("a.training-data-export"), Is.Empty);
    }

    [Test]
    public void AfterAFailedExport_ShowsTheSentence()
    {
        // Arrange: the export route sends the member back here when Training didn't answer
        _training.MyPrograms = [AProgramWith(null, null)];
        Services.GetRequiredService<NavigationManager>().NavigateTo("/mine-pt-forloeb?eksport=fejl");

        // Act
        IRenderedComponent<MyTrainingPrograms> cut = Render<MyTrainingPrograms>();

        // Assert
        Assert.That(cut.Find(".alert").TextContent, Does.Contain(TrainingTexts.ExportUnavailable));
    }

    [Test]
    public void WithoutAFailedExport_ShowsNoAlert()
    {
        // Arrange
        _training.MyPrograms = [AProgramWith(null, null)];

        // Act
        IRenderedComponent<MyTrainingPrograms> cut = Render<MyTrainingPrograms>();

        // Assert
        Assert.That(cut.FindAll(".alert"), Is.Empty);
    }

    private static TrainingProgramResponse AProgramWith(TrainingData? trainingData, HealthData? healthData)
    {
        return new TrainingProgramResponse(
            Guid.NewGuid(),
            Guid.NewGuid(),
            new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.FromHours(1)),
            [new TrainingSessionResponse(Guid.NewGuid(), new DateTimeOffset(2026, 12, 3, 8, 0, 0, TimeSpan.FromHours(1)), trainingData, healthData)],
            Active: true);
    }
}
