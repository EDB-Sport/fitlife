using System.Net;
using System.Security.Claims;
using Bunit;
using Bunit.TestDoubles;
using FitLife.Authentication;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Identity;
using MemberPortal.Web.Clients.Membership;
using MemberPortal.Web.Clients.Notification;
using MemberPortal.Web.Clients.Training;
using MemberPortal.Web.Components.Pages.Staff;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// <c>/personale/pt-forloeb</c>: on each træningspas the Træner writes its træningsdata and helbredsdata (#1113), and sees the
/// træningsdata written; the helbredsdata are not shown, as a trainer reads them only through the logged read (#1112).
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class StaffTrainingSessionDataTests : BunitContext
{
    private static readonly Guid Louise = new("77777777-7777-4777-8777-777777777777");
    private static readonly Guid AnnaMember = new("aaaaaaaa-2222-4222-8222-222222222222");
    private static readonly Guid SessionId = new("0b6f5f7e-2f0c-4b8e-9a51-6d2f4c1e7a90");
    private static readonly DateTimeOffset SessionStart = new(2026, 12, 10, 17, 0, 0, TimeSpan.Zero);

    private readonly FakeTrainingClient _training = new();

    public StaffTrainingSessionDataTests()
    {
        var membership = new FakeMembershipClient();
        membership.Names[AnnaMember] = "Anna Hansen";
        Services.AddSingleton<ITrainingClient>(_training);
        Services.AddSingleton<IIdentityClient>(new FakeIdentityClient(token: null));
        Services.AddSingleton<IMembershipClient>(membership);
        Services.AddSingleton<INotificationClient>(new FakeNotificationClient()); // the page's form for a Notifikation (#1118)
        BunitAuthorizationContext authorization = AddAuthorization();
        authorization.SetAuthorized("louise@fitlife.test").SetRoles(FitLifeRoles.Traener).SetPolicies(FitLifePolicies.TraenerOrAdmin);
        authorization.SetClaims(new Claim(FitLifeJwt.AccountIdClaim, Louise.ToString()));
        _training.Programs = [Program(trainingData: null)];
    }

    [Test]
    public void ATrainingSession_HasAFormForItsTrainingDataAndOneForItsHealthData_EachInputWithALabel()
    {
        // Act
        IRenderedComponent<StaffTrainingPrograms> cut = Render<StaffTrainingPrograms>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.FindAll("form.training-data"), Has.Count.EqualTo(1));
            Assert.That(cut.FindAll("form.health-data"), Has.Count.EqualTo(1));
            foreach (AngleSharp.Dom.IElement input in cut.FindAll("form.training-data input, form.training-data textarea, form.health-data input"))
            {
                Assert.That(cut.FindAll($"label[for='{input.Id}']"), Has.Count.EqualTo(1), $"the input {input.Id} has a label");
            }
        });
    }

    [Test]
    public void TrainingData_WithAnExerciseAndNotes_SendsThemForTheTrainingSessionAndShowsTheConfirmation()
    {
        // Arrange
        IRenderedComponent<StaffTrainingPrograms> cut = Render<StaffTrainingPrograms>();
        cut.Find($"#traeningsdata-{SessionId}-ovelse-1").Change("Squat");
        cut.Find($"#traeningsdata-{SessionId}-saet-1").Change("3");
        cut.Find($"#traeningsdata-{SessionId}-gentagelser-1").Change("8");
        cut.Find($"#traeningsdata-{SessionId}-belastning-1").Change("62.5");
        cut.Find($"#traeningsdata-{SessionId}-noter").Change("Godt pas");

        // Act
        cut.Find("form.training-data").Submit();

        // Assert: the empty exercise rows are left out
        (Guid memberId, Guid sessionId, TrainingData data) = _training.RecordedTrainingData.Single();
        Assert.Multiple(() =>
        {
            Assert.That((memberId, sessionId), Is.EqualTo((AnnaMember, SessionId)));
            Assert.That(data.Exercises, Is.EqualTo(new[] { new Exercise("Squat", 3, 8, 62.5m) }));
            Assert.That(data.Notes, Is.EqualTo("Godt pas"));
            Assert.That(cut.Find(".alert").TextContent, Does.Contain(TrainingSessionDataTexts.TrainingDataSaved));
        });
    }

    [Test]
    public void TrainingData_WhenTrainingSaysItIsInvalid_SaysWhatIsMissing()
    {
        // Arrange
        _training.TrainingDataAnswer = ClientResult.Problem<int?>(HttpStatusCode.BadRequest, "TrainingDataInvalid");
        IRenderedComponent<StaffTrainingPrograms> cut = Render<StaffTrainingPrograms>();
        cut.Find($"#traeningsdata-{SessionId}-ovelse-1").Change("Squat");

        // Act
        cut.Find("form.training-data").Submit();

        // Assert
        Assert.That(cut.Find(".alert").TextContent, Does.Contain(TrainingSessionDataTexts.TrainingDataInvalid));
    }

    [Test]
    public void TrainingData_Written_IsShownOnTheTrainingSession()
    {
        // Arrange
        _training.Programs = [Program(new TrainingData([new Exercise("Squat", 3, 8, 62.5m)], "Godt pas"))];

        // Act
        IRenderedComponent<StaffTrainingPrograms> cut = Render<StaffTrainingPrograms>();

        // Assert
        string written = cut.Find(".training-session .written-training-data").TextContent;
        Assert.That(written, Does.Contain("Squat: 3 sæt × 8 gentagelser, 62,5 kg").And.Contain("Godt pas"));
    }

    [Test]
    public void HealthData_WithPulseAndWeight_SendsThemForTheTrainingSessionAndShowsTheConfirmation()
    {
        // Arrange
        IRenderedComponent<StaffTrainingPrograms> cut = Render<StaffTrainingPrograms>();
        cut.Find($"#helbredsdata-{SessionId}-puls").Change("142");
        cut.Find($"#helbredsdata-{SessionId}-vaegt").Change("81.5");

        // Act
        cut.Find("form.health-data").Submit();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_training.RecordedHealthData, Is.EqualTo(new[] { (AnnaMember, SessionId, new HealthData(142, 81.5m)) }));
            Assert.That(cut.Find(".alert").TextContent, Does.Contain(TrainingSessionDataTexts.HealthDataSaved));
        });
    }

    [Test]
    public void HealthData_WithoutTheMembersSamtykke_SaysNothingWasSaved()
    {
        // Arrange
        _training.HealthDataAnswer = ClientResult.Problem<int?>(HttpStatusCode.Forbidden, "ConsentNotGiven");
        IRenderedComponent<StaffTrainingPrograms> cut = Render<StaffTrainingPrograms>();
        cut.Find($"#helbredsdata-{SessionId}-puls").Change("142");

        // Act
        cut.Find("form.health-data").Submit();

        // Assert
        Assert.That(cut.Find(".alert").TextContent, Does.Contain(TrainingSessionDataTexts.ConsentNotGiven));
    }

    [Test]
    public void HealthData_WhenTrainingIsUnavailable_ShowsTheGenericSentence()
    {
        // Arrange
        IRenderedComponent<StaffTrainingPrograms> cut = Render<StaffTrainingPrograms>();
        _training.PostFailure = new TrainingUnavailableException("down");
        cut.Find($"#helbredsdata-{SessionId}-puls").Change("142");

        // Act
        cut.Find("form.health-data").Submit();

        // Assert
        Assert.That(cut.Find(".alert").TextContent, Does.Contain(ErrorSentences.Generic));
    }

    private static TrainingProgramResponse Program(TrainingData? trainingData)
    {
        return new TrainingProgramResponse(
            AnnaMember, Louise, new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero), [new TrainingSessionResponse(SessionId, SessionStart, trainingData)], Active: true);
    }
}
