using AngleSharp.Dom;
using Bunit;
using FitLife.Authentication;
using MemberPortal.Web.Clients.Identity;
using MemberPortal.Web.Clients.Membership;
using MemberPortal.Web.Clients.Notification;
using MemberPortal.Web.Components.Pages.Staff;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// The staff page <c>/personale/beskeder</c> (#740): a member cannot open it, and staff look up a member's Notification
/// delivery log. The real [Authorize] gate is in the integration tests, because only the real pipeline reads it.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class NotificationLogTests : BunitContext
{
    private static readonly Guid AnnaAccount = new("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa");
    private static readonly Guid BoAccount = new("bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb");
    private static readonly string[] MemberEmails = ["anna@fitlife.test"];
    private static readonly Guid AnnaMember = new("11111111-1111-4111-8111-111111111111");

    private readonly FakeNotificationClient _notifications = new();
    private readonly FakeIdentityClient _identity = new(token: null);
    private readonly FakeMembershipClient _membership = new();

    public NotificationLogTests()
    {
        // Staff choose a member by e-mail address (#894): Identity lists the accounts, Membership maps one to its member id
        _identity.Accounts.Add(new AccountResponse(AnnaAccount, "anna@fitlife.test", [FitLifeRoles.Medlem]));
        _identity.Accounts.Add(new AccountResponse(BoAccount, "bo@fitlife.test", [FitLifeRoles.Traener]));
        _membership.MemberIds[AnnaAccount] = AnnaMember;
        Services.AddSingleton<INotificationClient>(_notifications);
        Services.AddSingleton<IIdentityClient>(_identity);
        Services.AddSingleton<IMembershipClient>(_membership);
    }

    [Test]
    public void NotificationLog_AsAMember_IsNotShown()
    {
        // Arrange: a member without the staff policy
        AddAuthorization().SetAuthorized("medlem@fitlife.test").SetRoles(FitLifeRoles.Medlem);

        // Act
        IRenderedComponent<NotificationLog> cut = Render<NotificationLog>();

        // Assert
        Assert.That(cut.FindAll("form.notification-log-form"), Is.Empty);
        Assert.That(cut.FindAll("table.notification-log"), Is.Empty);
        Assert.That(_notifications.Calls, Is.Zero);
    }

    [Test]
    public void NotificationLog_AsStaff_ShowsTheEntriesForTheChosenMember()
    {
        // Arrange: Admin is staff too, and Notification sends the newest first
        AddAuthorization().SetAuthorized("admin@fitlife.test").SetPolicies(FitLifePolicies.TraenerOrAdmin);
        _notifications.Entries =
        [
            new NotificationResponse(
                "notification-1", "member-1", "ReservationMade", "Du har fået en plads på Hold.", new DateTimeOffset(2026, 11, 30, 9, 5, 0, TimeSpan.FromHours(1))),
            new NotificationResponse(
                "notification-2", "member-1", "MembershipPaused", "Dit medlemskab er sat på pause.", new DateTimeOffset(2026, 11, 29, 14, 30, 0, TimeSpan.FromHours(1))),
        ];
        IRenderedComponent<NotificationLog> cut = Render<NotificationLog>();

        // Act
        cut.Find("#account-id").Change(AnnaAccount.ToString());
        cut.Find("form.notification-log-form").Submit();

        // Assert
        Assert.That(_notifications.MemberId, Is.EqualTo(AnnaMember.ToString()));
        Assert.That(_notifications.AccessToken, Is.Null, "staff read with the cookie's own token");
        IElement[] rows = [.. cut.FindAll("table.notification-log tbody tr")];
        Assert.That(rows.Count, Is.EqualTo(2));
        Assert.That(cut.FindAll(".notification-kind"), Is.Empty, "the event's English type is left out (#894)");
        Assert.That(rows[0].QuerySelector(".notification-time")?.TextContent, Is.EqualTo("30-11-2026 09:05"));
        Assert.That(rows[0].QuerySelector(".notification-text")?.TextContent, Is.EqualTo("Du har fået en plads på Hold."));
        Assert.That(rows[1].QuerySelector(".notification-time")?.TextContent, Is.EqualTo("29-11-2026 14:30"));
    }

    [Test]
    public void NotificationLog_AsATraenerWithNothingToShow_DoesNotClaimTheMemberGotNone()
    {
        // Arrange: a Træner gets only the Booking notifications (#1278), so an empty answer doesn't mean the member got none
        AddAuthorization().SetAuthorized("traener@fitlife.test").SetPolicies(FitLifePolicies.TraenerOrAdmin).SetRoles(FitLifeRoles.Traener);
        _notifications.Entries = [];
        IRenderedComponent<NotificationLog> cut = Render<NotificationLog>();

        // Act
        cut.Find("#account-id").Change(AnnaAccount.ToString());
        cut.Find("form.notification-log-form").Submit();

        // Assert
        Assert.That(cut.Find("p.text-muted").TextContent, Is.EqualTo("Der er ingen notifikationer at vise for medlemmet."));
    }

    [Test]
    public void NotificationLog_WithNoEntries_ShowsTheEmptySentence()
    {
        // Arrange
        AddAuthorization().SetAuthorized("traener@fitlife.test").SetPolicies(FitLifePolicies.TraenerOrAdmin);
        _notifications.Entries = [];
        IRenderedComponent<NotificationLog> cut = Render<NotificationLog>();

        // Act
        cut.Find("#account-id").Change(AnnaAccount.ToString());
        cut.Find("form.notification-log-form").Submit();

        // Assert
        Assert.That(cut.Find("p.text-muted").TextContent, Is.EqualTo(NotificationLog.NoEntriesSentence));
        Assert.That(cut.FindAll("table.notification-log"), Is.Empty);
    }

    [Test]
    public void NotificationLog_WhenNotificationIsUnreachable_ShowsTheSentence()
    {
        // Arrange
        AddAuthorization().SetAuthorized("traener@fitlife.test").SetPolicies(FitLifePolicies.TraenerOrAdmin);
        _notifications.Failure = new NotificationUnavailableException("Notification answered 500: System.InvalidOperationException");
        IRenderedComponent<NotificationLog> cut = Render<NotificationLog>();

        // Act
        cut.Find("#account-id").Change(AnnaAccount.ToString());
        cut.Find("form.notification-log-form").Submit();

        // Assert: the sentence and nothing from the error
        Assert.That(cut.Find("[role=alert]").TextContent.Trim(), Is.EqualTo(ErrorSentences.Generic));
        Assert.That(cut.FindAll("table.notification-log"), Is.Empty);
        Assert.That(VisibleText.Of(cut.Markup), Does.Not.Contain("500").And.Not.Contain("Exception"));
    }

    [Test]
    public void NotificationLog_AsStaff_ListsTheMembersByEmailAddress()
    {
        // Arrange
        AddAuthorization().SetAuthorized("traener@fitlife.test").SetPolicies(FitLifePolicies.TraenerOrAdmin);

        // Act
        IRenderedComponent<NotificationLog> cut = Render<NotificationLog>();

        // Assert: a labelled list of the accounts with the role Medlem, by e-mail address, valued by account id
        IElement select = cut.Find("select#account-id");
        Assert.That(cut.Find("label[for=account-id]").TextContent.Trim(), Is.EqualTo(StaffTexts.MemberLabel));
        string[] emails = [.. select.QuerySelectorAll("option[value]:not([value=''])").Select(option => option.TextContent.Trim())];
        Assert.That(emails, Is.EqualTo(MemberEmails));
        Assert.That(select.QuerySelector($"option[value='{AnnaAccount}']"), Is.Not.Null);
    }

    [Test]
    public void NotificationLog_ForAnAccountThatHasNotJoined_ShowsTheSentence()
    {
        // Arrange: Membership answers 404 for the account
        AddAuthorization().SetAuthorized("traener@fitlife.test").SetPolicies(FitLifePolicies.TraenerOrAdmin);
        _membership.MemberIds.Clear();
        IRenderedComponent<NotificationLog> cut = Render<NotificationLog>();

        // Act
        cut.Find("#account-id").Change(AnnaAccount.ToString());
        cut.Find("form.notification-log-form").Submit();

        // Assert
        Assert.That(cut.Find("[role=alert]").TextContent.Trim(), Is.EqualTo(StaffTexts.NotAMember));
        Assert.That(_notifications.Calls, Is.Zero);
    }

    [Test]
    public void NotificationLog_WhenIdentityIsUnreachable_ShowsTheSentence()
    {
        // Arrange
        AddAuthorization().SetAuthorized("traener@fitlife.test").SetPolicies(FitLifePolicies.TraenerOrAdmin);
        _identity.AccountsFailure = new IdentityUnavailableException("Identity answered 500.");

        // Act
        IRenderedComponent<NotificationLog> cut = Render<NotificationLog>();

        // Assert
        Assert.That(cut.Find("[role=alert]").TextContent.Trim(), Is.EqualTo(ErrorSentences.Generic));
        Assert.That(VisibleText.Of(cut.Markup), Does.Not.Contain("500"));
    }

    [Test]
    public void NotificationLog_ShowsWhoSentEachNotification()
    {
        // Arrange: one from FitLife's own events, and one a personlig træner wrote (#1118), which carries the trainer's account
        AddAuthorization().SetAuthorized("admin@fitlife.test").SetPolicies(FitLifePolicies.TraenerOrAdmin);
        _notifications.Entries =
        [
            new NotificationResponse(
                "trainer-notification:1:member-1", "member-1", "TrainerNotification", "Husk vand.", new DateTimeOffset(2026, 12, 9, 9, 0, 0, TimeSpan.FromHours(1)), BoAccount.ToString()),
            new NotificationResponse(
                "notification-1", "member-1", "ReservationMade", "Du har fået en plads på Hold.", new DateTimeOffset(2026, 11, 30, 9, 5, 0, TimeSpan.FromHours(1))),
        ];
        IRenderedComponent<NotificationLog> cut = Render<NotificationLog>();

        // Act
        cut.Find("#account-id").Change(AnnaAccount.ToString());
        cut.Find("form.notification-log-form").Submit();

        // Assert: the trainer by their e-mail address, the event by FitLife
        IElement[] rows = [.. cut.FindAll("table.notification-log tbody tr")];
        Assert.Multiple(() =>
        {
            Assert.That(rows[0].QuerySelector(".notification-sender")?.TextContent, Is.EqualTo("bo@fitlife.test"));
            Assert.That(rows[1].QuerySelector(".notification-sender")?.TextContent, Is.EqualTo(StaffTexts.SentByFitLife));
        });
    }
}
