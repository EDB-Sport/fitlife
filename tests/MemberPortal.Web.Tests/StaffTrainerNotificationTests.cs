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
/// <c>/personale/pt-forloeb</c>: a Træner writes a Notifikation and sends it to one of their members or to all their active
/// members (#1118). The form posts it to Notification, which checks the members with Training.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class StaffTrainerNotificationTests : BunitContext
{
    private static readonly Guid Louise = new("77777777-7777-4777-8777-777777777777");
    private static readonly Guid AnnaMember = new("aaaaaaaa-2222-4222-8222-222222222222");
    private static readonly Guid BoMember = new("bbbbbbbb-2222-4222-8222-222222222222");
    private static readonly string[] AllOrEachMember = [StaffTexts.AllActiveMembers, "Anna Hansen", "Bo Berg"];

    private readonly FakeTrainingClient _training = new();
    private readonly FakeNotificationClient _notifications = new();
    private readonly FakeMembershipClient _membership = new();

    public StaffTrainerNotificationTests()
    {
        _training.Programs =
        [
            new TrainingProgramResponse(AnnaMember, Louise, new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero), [], Active: true),
            new TrainingProgramResponse(BoMember, Louise, new DateTimeOffset(2026, 6, 1, 9, 0, 0, TimeSpan.Zero), [], Active: false),
        ];
        _membership.Names[AnnaMember] = "Anna Hansen";
        _membership.Names[BoMember] = "Bo Berg";
        Services.AddSingleton<ITrainingClient>(_training);
        Services.AddSingleton<INotificationClient>(_notifications);
        Services.AddSingleton<IIdentityClient>(new FakeIdentityClient(token: null));
        Services.AddSingleton<IMembershipClient>(_membership);
        BunitAuthorizationContext authorization = AddAuthorization();
        authorization.SetAuthorized("louise@fitlife.test").SetRoles(FitLifeRoles.Traener).SetPolicies(FitLifePolicies.TraenerOrAdmin);
        authorization.SetClaims(new Claim(FitLifeJwt.AccountIdClaim, Louise.ToString()));
    }

    [Test]
    public void TheForm_OffersAllActiveMembersOrEachMemberByName()
    {
        // Act
        IRenderedComponent<StaffTrainingPrograms> cut = Render<StaffTrainingPrograms>();

        // Assert: the recipient and the text each have a label tied to them
        Assert.Multiple(() =>
        {
            Assert.That(cut.FindAll("#notification-member option").Select(option => option.TextContent), Is.EqualTo(AllOrEachMember));
            Assert.That(cut.Find("label[for=notification-member]"), Is.Not.Null);
            Assert.That(cut.Find("label[for=notification-text]"), Is.Not.Null);
            Assert.That(cut.Find("#notification-text").GetAttribute("maxlength"), Is.EqualTo("500"));
        });
    }

    [Test]
    public void Send_ToOneMember_SendsTheirMemberIdAndTheTextAndShowsTheConfirmation()
    {
        // Arrange
        _notifications.SendAnswer = ClientResult.Ok(1);
        IRenderedComponent<StaffTrainingPrograms> cut = Render<StaffTrainingPrograms>();
        cut.Find("#notification-member").Change(AnnaMember.ToString());
        cut.Find("#notification-text").Change("Husk vand.");

        // Act
        cut.Find("form.send-notification").Submit();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_notifications.Sent, Is.EqualTo(new (Guid?, string)[] { (AnnaMember, "Husk vand.") }));
            Assert.That(cut.Find(".alert").TextContent, Does.Contain(StaffTexts.NotificationSent(1)));
        });
    }

    [Test]
    public void Send_ToAllActiveMembers_SendsNoMemberAndSaysHowManyGotIt()
    {
        // Arrange
        _notifications.SendAnswer = ClientResult.Ok(2);
        IRenderedComponent<StaffTrainingPrograms> cut = Render<StaffTrainingPrograms>();
        cut.Find("#notification-text").Change("Lukket fredag.");

        // Act
        cut.Find("form.send-notification").Submit();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_notifications.Sent, Is.EqualTo(new (Guid?, string)[] { (null, "Lukket fredag.") }));
            Assert.That(cut.Find(".alert").TextContent, Does.Contain(StaffTexts.NotificationSent(2)));
        });
    }

    [Test]
    public void Send_WithoutAText_AsksForOneAndSendsNothing()
    {
        // Arrange
        IRenderedComponent<StaffTrainingPrograms> cut = Render<StaffTrainingPrograms>();

        // Act
        cut.Find("form.send-notification").Submit();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_notifications.Sent, Is.Empty);
            Assert.That(cut.Markup, Does.Contain(StaffTexts.NotificationTextMissing));
        });
    }

    [TestCase("NotYourMember")]
    [TestCase("NoActiveMembers")]
    [TestCase("TextTooLong")]
    public void Send_WhenNotificationRefuses_ShowsTheCodesSentence(string code)
    {
        // Arrange
        _notifications.SendAnswer = ClientResult.Problem<int>(HttpStatusCode.BadRequest, code);
        IRenderedComponent<StaffTrainingPrograms> cut = Render<StaffTrainingPrograms>();
        cut.Find("#notification-text").Change("Hej.");

        // Act
        cut.Find("form.send-notification").Submit();

        // Assert
        Assert.That(cut.Find(".alert").TextContent, Does.Contain(StaffTexts.ForNotificationCode(code)));
    }

    [Test]
    public void Send_WhenNotificationIsUnavailable_ShowsTheGenericSentence()
    {
        // Arrange
        _notifications.Failure = new NotificationUnavailableException("down");
        IRenderedComponent<StaffTrainingPrograms> cut = Render<StaffTrainingPrograms>();
        cut.Find("#notification-text").Change("Hej.");

        // Act
        cut.Find("form.send-notification").Submit();

        // Assert
        Assert.That(cut.Find(".alert").TextContent, Does.Contain(ErrorSentences.Generic));
    }
}
