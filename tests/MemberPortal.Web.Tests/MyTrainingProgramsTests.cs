using Bunit;
using Bunit.TestDoubles;
using FitLife.Authentication;
using MemberPortal.Web.Clients.Training;
using MemberPortal.Web.Components.Pages.Training;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary><c>/mine-pt-forloeb</c>: a member sees their PT-forløb and its træningspas (#1331).</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class MyTrainingProgramsTests : BunitContext
{
    private static readonly string[] TwoSessions = ["03-12-2026 08:00", "10-12-2026 17:00"];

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
                new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero),
                [
                    new TrainingSessionResponse(Guid.NewGuid(), new DateTimeOffset(2026, 12, 3, 8, 0, 0, TimeSpan.Zero)),
                    new TrainingSessionResponse(Guid.NewGuid(), new DateTimeOffset(2026, 12, 10, 17, 0, 0, TimeSpan.Zero)),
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
            Assert.That(cut.FindAll(".training-program li").Select(session => session.TextContent.Trim()), Is.EqualTo(TwoSessions));
        });
    }

    [Test]
    public void AProgramWithoutTrainingSessions_SaysSo()
    {
        // Arrange
        _training.MyPrograms = [new TrainingProgramResponse(Guid.NewGuid(), Guid.NewGuid(), new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero), [], Active: true)];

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
}
