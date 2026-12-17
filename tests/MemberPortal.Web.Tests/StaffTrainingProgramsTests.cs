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
/// <c>/personale/pt-forloeb</c>: a Træner starts a PT-forløb with a member and adds træningspas to it (#1331), and sees their
/// members in two lists, active and former, each linking to the member's PT-forløb (#1115).
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class StaffTrainingProgramsTests : BunitContext
{
    private static readonly Guid Louise = new("77777777-7777-4777-8777-777777777777");
    private static readonly Guid AnnaAccount = new("aaaaaaaa-1111-4111-8111-111111111111");
    private static readonly Guid AnnaMember = new("aaaaaaaa-2222-4222-8222-222222222222");
    private static readonly TrainingProgramResponse AnnasProgram = new(
        AnnaMember, Louise, new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.FromHours(1)), [new TrainingSessionResponse(Guid.NewGuid(), new DateTimeOffset(2026, 12, 10, 17, 0, 0, TimeSpan.FromHours(1)))], Active: true);

    private static readonly Guid BoMember = new("bbbbbbbb-2222-4222-8222-222222222222");
    private static readonly TrainingProgramResponse BosProgram = new(BoMember, Louise, new DateTimeOffset(2026, 6, 1, 9, 0, 0, TimeSpan.FromHours(2)), [], Active: false);

    private static readonly string[] AnnasSession = ["10-12-2026 17:00"];
    private static readonly string[] OnlyAnna = ["Anna Hansen"];
    private static readonly string[] OnlyBo = ["Bo Berg"];
    private static readonly string[] ChooseOrAnna = [StaffTexts.ChooseMember, "anna@fitlife.test"];

    private readonly FakeTrainingClient _training = new();
    private readonly FakeIdentityClient _identity = new(token: null);
    private readonly FakeMembershipClient _membership = new();

    public StaffTrainingProgramsTests()
    {
        _identity.Accounts.Add(new AccountResponse(AnnaAccount, "anna@fitlife.test", [FitLifeRoles.Medlem]));
        _identity.Accounts.Add(new AccountResponse(Louise, "louise@fitlife.test", [FitLifeRoles.Traener]));
        _membership.MemberIds[AnnaAccount] = AnnaMember;
        _membership.Names[AnnaMember] = "Anna Hansen";
        Services.AddSingleton<ITrainingClient>(_training);
        Services.AddSingleton<IIdentityClient>(_identity);
        Services.AddSingleton<IMembershipClient>(_membership);
        Services.AddSingleton<INotificationClient>(new FakeNotificationClient()); // the page's form for a Notifikation (#1118)
        BunitAuthorizationContext authorization = AddAuthorization();
        authorization.SetAuthorized("louise@fitlife.test").SetRoles(FitLifeRoles.Traener).SetPolicies(FitLifePolicies.TraenerOrAdmin);
        authorization.SetClaims(new Claim(FitLifeJwt.AccountIdClaim, Louise.ToString()));
    }

    [Test]
    public void WithPrograms_ShowsEachMembersNameAndTheirTrainingSessions()
    {
        // Arrange
        _training.Programs = [AnnasProgram];

        // Act
        IRenderedComponent<StaffTrainingPrograms> cut = Render<StaffTrainingPrograms>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("h1").TextContent, Is.EqualTo("PT-forløb"));
            Assert.That(cut.Find(".training-program h2").TextContent, Is.EqualTo("Anna Hansen"));
            Assert.That(cut.FindAll(".training-program li").Select(session => session.TextContent.Trim()), Is.EqualTo(AnnasSession));
        });
    }

    [Test]
    public void AMemberWithoutAName_IsShownAsSuch()
    {
        // Arrange
        _training.Programs = [AnnasProgram];
        _membership.Names.Clear();

        // Act
        IRenderedComponent<StaffTrainingPrograms> cut = Render<StaffTrainingPrograms>();

        // Assert
        Assert.That(cut.Find(".training-program h2").TextContent, Is.EqualTo(StaffTexts.MemberWithoutName));
    }

    [Test]
    public void WithoutPrograms_SaysSoAndOffersOnlyTheMembersToStartOneWith()
    {
        // Act
        IRenderedComponent<StaffTrainingPrograms> cut = Render<StaffTrainingPrograms>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Markup, Does.Contain(StaffTexts.NoTrainingPrograms));
            Assert.That(cut.FindAll("#program-member option").Select(option => option.TextContent), Is.EqualTo(ChooseOrAnna));
            Assert.That(cut.FindAll("#session-program"), Is.Empty);
        });
    }

    [Test]
    public void WhenTrainingIsUnavailable_ShowsTheSentenceAndNoEmptyText()
    {
        // Arrange
        _training.Failure = new TrainingUnavailableException("down");

        // Act
        IRenderedComponent<StaffTrainingPrograms> cut = Render<StaffTrainingPrograms>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find(".alert").TextContent, Does.Contain(StaffTexts.TrainingProgramsUnavailable));
            Assert.That(cut.Markup, Does.Not.Contain(StaffTexts.NoTrainingPrograms));
        });
    }

    [Test]
    public void Start_WithAMember_SendsTheirMemberIdAndShowsTheConfirmation()
    {
        // Arrange
        IRenderedComponent<StaffTrainingPrograms> cut = Render<StaffTrainingPrograms>();
        cut.Find("#program-member").Change(AnnaAccount.ToString());

        // Act
        cut.Find("form.start-program").Submit();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_training.Started, Is.EqualTo(new[] { AnnaMember }));
            Assert.That(cut.Find(".alert").TextContent, Does.Contain(StaffTexts.TrainingProgramStarted));
        });
    }

    [Test]
    public void Start_WithAnAccountThatIsNotAMember_SaysSoAndAsksTrainingNothing()
    {
        // Arrange
        _membership.MemberIds.Clear();
        IRenderedComponent<StaffTrainingPrograms> cut = Render<StaffTrainingPrograms>();
        cut.Find("#program-member").Change(AnnaAccount.ToString());

        // Act
        cut.Find("form.start-program").Submit();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_training.Started, Is.Empty);
            Assert.That(cut.Find(".alert").TextContent, Does.Contain(StaffTexts.ProgramMemberNotAMember));
        });
    }

    [Test]
    public void Start_WhenTrainingSaysItIsAlreadyStarted_SaysSo()
    {
        // Arrange
        _training.StartAnswer = ClientResult.Problem<int?>(HttpStatusCode.Conflict, "ProgramAlreadyStarted");
        IRenderedComponent<StaffTrainingPrograms> cut = Render<StaffTrainingPrograms>();
        cut.Find("#program-member").Change(AnnaAccount.ToString());

        // Act
        cut.Find("form.start-program").Submit();

        // Assert
        Assert.That(cut.Find(".alert").TextContent, Does.Contain(StaffTexts.TrainingProgramAlreadyStarted));
    }

    [Test]
    public void Start_WithoutChoosingAMember_AsksForOneAndAsksTrainingNothing()
    {
        // Arrange
        IRenderedComponent<StaffTrainingPrograms> cut = Render<StaffTrainingPrograms>();

        // Act
        cut.Find("form.start-program").Submit();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_training.Started, Is.Empty);
            Assert.That(cut.Markup, Does.Contain(StaffTexts.MemberRequired));
        });
    }

    [Test]
    public void AddSession_ToAProgram_SendsTheTimeAsEnteredAndShowsTheConfirmation()
    {
        // Arrange
        _training.Programs = [AnnasProgram];
        IRenderedComponent<StaffTrainingPrograms> cut = Render<StaffTrainingPrograms>();
        cut.Find("#session-program").Change(AnnaMember.ToString());
        cut.Find("#session-day").Change("2026-12-12");
        cut.Find("#session-from").Change("18:00");

        // Act
        cut.Find("form.add-session").Submit();

        // Assert: as on every staff page, the clock time entered is sent at offset zero (StaffTime)
        Assert.Multiple(() =>
        {
            Assert.That(_training.AddedSessions, Is.EqualTo(new[] { (AnnaMember, new DateTimeOffset(2026, 12, 12, 18, 0, 0, TimeSpan.FromHours(1))) }));
            Assert.That(cut.Find(".alert").TextContent, Does.Contain(StaffTexts.TrainingSessionAdded));
        });
    }

    [Test]
    public void AddSession_WhenTrainingIsUnavailable_ShowsTheGenericSentence()
    {
        // Arrange
        _training.Programs = [AnnasProgram];
        IRenderedComponent<StaffTrainingPrograms> cut = Render<StaffTrainingPrograms>();
        _training.PostFailure = new TrainingUnavailableException("down");
        cut.Find("#session-program").Change(AnnaMember.ToString());
        cut.Find("#session-day").Change("2026-12-12");
        cut.Find("#session-from").Change("18:00");

        // Act
        cut.Find("form.add-session").Submit();

        // Assert
        Assert.That(cut.Find(".alert").TextContent, Does.Contain(ErrorSentences.Generic));
    }

    [Test]
    public void WithActiveAndFormerPrograms_ListsTheMembersInTwoLists()
    {
        // Arrange
        _training.Programs = [AnnasProgram, BosProgram];
        _membership.Names[BoMember] = "Bo Berg";

        // Act
        IRenderedComponent<StaffTrainingPrograms> cut = Render<StaffTrainingPrograms>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("#active-members h2").TextContent, Is.EqualTo(StaffTexts.ActiveMembersHeading));
            Assert.That(cut.FindAll("#active-members li").Select(member => member.TextContent.Trim()), Is.EqualTo(OnlyAnna));
            Assert.That(cut.Find("#former-members h2").TextContent, Is.EqualTo(StaffTexts.FormerMembersHeading));
            Assert.That(cut.FindAll("#former-members li").Select(member => member.TextContent.Trim()), Is.EqualTo(OnlyBo));
        });
    }

    [Test]
    public void AMemberInTheList_LinksToTheirProgramWithItsTrainingSessions()
    {
        // Arrange
        _training.Programs = [AnnasProgram];

        // Act
        IRenderedComponent<StaffTrainingPrograms> cut = Render<StaffTrainingPrograms>();

        // Assert
        string? target = cut.Find("#active-members a").GetAttribute("href");
        Assert.Multiple(() =>
        {
            Assert.That(target, Is.EqualTo($"#pt-forloeb-{AnnaMember}"));
            Assert.That(cut.FindAll($"{target} li").Select(session => session.TextContent.Trim()), Is.EqualTo(AnnasSession));
        });
    }

    [Test]
    public void WithOnlyActivePrograms_SaysThereAreNoFormerMembers()
    {
        // Arrange
        _training.Programs = [AnnasProgram];

        // Act
        IRenderedComponent<StaffTrainingPrograms> cut = Render<StaffTrainingPrograms>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.FindAll("#former-members li"), Is.Empty);
            Assert.That(cut.Find("#former-members").TextContent, Does.Contain(StaffTexts.NoFormerMembers));
        });
    }
}
