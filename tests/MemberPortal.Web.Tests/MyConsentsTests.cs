using AngleSharp.Dom;
using Bunit;
using Bunit.TestDoubles;
using FitLife.Authentication;
using MemberPortal.Web.Clients.Training;
using MemberPortal.Web.Components.Pages.Training;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// <c>/mit-samtykke</c>: a member gives and withdraws their Samtykke to each personlig træner they have a PT-forløb with,
/// and sees the log of who read their helbredsdata (#1327).
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class MyConsentsTests : BunitContext
{
    private static readonly Guid Louise = new("77777777-7777-4777-8777-777777777777");
    private static readonly Guid Mette = new("88888888-8888-4888-8888-888888888888");
    private static readonly DateTimeOffset LouiseStarted = new(2026, 12, 1, 9, 0, 0, TimeSpan.FromHours(1));
    private static readonly DateTimeOffset MetteStarted = new(2026, 12, 5, 10, 0, 0, TimeSpan.FromHours(1));

    private readonly FakeTrainingClient _training = new();

    public MyConsentsTests()
    {
        Services.AddSingleton<ITrainingClient>(_training);
        BunitAuthorizationContext authorization = AddAuthorization();
        authorization.SetAuthorized("anna@fitlife.test").SetRoles(FitLifeRoles.Medlem).SetPolicies(FitLifePolicies.Medlem);
    }

    [Test]
    public void WithTrainers_ShowsEachOneWithGiveOrWithdrawFromTheirSamtykke()
    {
        // Arrange: two PT-forløb, and a Samtykke to the first personlige træner only
        _training.MyPrograms = [Program(Louise, LouiseStarted), Program(Mette, MetteStarted)];
        _training.Consents = [new ConsentResponse(Louise, LouiseStarted)];

        // Act
        IRenderedComponent<MyConsents> cut = Render<MyConsents>();

        // Assert
        IReadOnlyList<IElement> rows = cut.FindAll(".trainer-consent");
        IReadOnlyList<IElement> buttons = cut.FindAll(".trainer-consent button");
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("h1").TextContent, Is.EqualTo(TrainingTexts.ConsentHeading));
            Assert.That(rows, Has.Count.EqualTo(2));
            Assert.That(rows[0].TextContent, Does.Contain("PT-forløb fra").And.Contain("01-12-2026"));
            Assert.That(AccessibleName.VisibleOf(buttons[0]), Is.EqualTo(TrainingTexts.WithdrawConsent));
            Assert.That(rows[1].TextContent, Does.Contain("PT-forløb fra").And.Contain("05-12-2026"));
            Assert.That(AccessibleName.VisibleOf(buttons[1]), Is.EqualTo(TrainingTexts.GiveConsent));
        });
    }

    [Test]
    public void EachButton_PostsItsTrainersIdToTheAlwaysRenderedFormForItsAction()
    {
        // Arrange: the forms are on every page, so a POST for a trainer no longer listed still finds its form
        _training.MyPrograms = [Program(Louise, LouiseStarted), Program(Mette, MetteStarted)];
        _training.Consents = [new ConsentResponse(Louise, LouiseStarted)];

        // Act
        IRenderedComponent<MyConsents> cut = Render<MyConsents>();

        // Assert
        IElement withdraw = cut.FindAll(".trainer-consent button")[0];
        IElement give = cut.FindAll(".trainer-consent button")[1];
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("form.give-consent").Id, Is.EqualTo(MyConsents.GiveFormName));
            Assert.That(cut.Find("form.withdraw-consent").Id, Is.EqualTo(MyConsents.WithdrawFormName));
            Assert.That((withdraw.GetAttribute("form"), withdraw.GetAttribute("name"), withdraw.GetAttribute("value")), Is.EqualTo((MyConsents.WithdrawFormName, "WithdrawTrainerId", Louise.ToString())));
            Assert.That((give.GetAttribute("form"), give.GetAttribute("name"), give.GetAttribute("value")), Is.EqualTo((MyConsents.GiveFormName, "GiveTrainerId", Mette.ToString())));
        });
    }

    [Test]
    public void TheReadLog_ShowsWhoReadTheHelbredsdataAndWhen_NewestFirst()
    {
        // Arrange: Training sends the log newest first, and both reads are by the trainer of the PT-forløb
        _training.MyPrograms = [Program(Louise, LouiseStarted)];
        _training.Reads =
        [
            new HealthDataReadResponse(Louise, new DateTimeOffset(2026, 12, 3, 8, 0, 0, TimeSpan.FromHours(1))),
            new HealthDataReadResponse(Louise, new DateTimeOffset(2026, 12, 2, 17, 30, 0, TimeSpan.FromHours(1))),
        ];

        // Act
        IRenderedComponent<MyConsents> cut = Render<MyConsents>();

        // Assert
        IReadOnlyList<IElement> rows = cut.FindAll(".read-log li");
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find(".read-log h2").TextContent, Is.EqualTo(TrainingTexts.ReadsHeading));
            Assert.That(cut.FindAll(".read-log li time").Select(time => time.TextContent), Is.EqualTo<string[]>(["03-12-2026 08:00", "02-12-2026 17:30"]));
            Assert.That(rows[0].TextContent, Does.Contain("Læst af din personlige træner (PT-forløb fra 01-12-2026)"));
        });
    }

    [Test]
    public void WithoutTrainers_SaysSo()
    {
        // Act
        IRenderedComponent<MyConsents> cut = Render<MyConsents>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Markup, Does.Contain(TrainingTexts.NoTrainers));
            Assert.That(cut.FindAll(".trainer-consent"), Is.Empty);
        });
    }

    [Test]
    public void WithoutReads_SaysSo()
    {
        // Act
        IRenderedComponent<MyConsents> cut = Render<MyConsents>();

        // Assert
        Assert.That(cut.Markup, Does.Contain(TrainingTexts.NoReads));
    }

    [Test]
    public void WhenTrainingIsUnavailable_ShowsTheSentenceAndNoEmptyText()
    {
        // Arrange
        _training.Failure = new TrainingUnavailableException("down");

        // Act
        IRenderedComponent<MyConsents> cut = Render<MyConsents>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("[role=alert]").TextContent, Is.EqualTo(TrainingTexts.ConsentUnavailable));
            Assert.That(cut.Markup, Does.Not.Contain(TrainingTexts.NoTrainers));
            Assert.That(cut.Markup, Does.Not.Contain(TrainingTexts.NoReads));
        });
    }

    [Test]
    public void WhenTheListsFail_StillHasBothForms()
    {
        // Arrange
        _training.Failure = new TrainingUnavailableException("down");

        // Act
        IRenderedComponent<MyConsents> cut = Render<MyConsents>();

        // Assert
        Assert.That(cut.FindAll("form.give-consent, form.withdraw-consent"), Has.Count.EqualTo(2));
    }

    private static TrainingProgramResponse Program(Guid trainerId, DateTimeOffset startedAt)
    {
        return new TrainingProgramResponse(Guid.NewGuid(), trainerId, startedAt, [], Active: true);
    }
}
