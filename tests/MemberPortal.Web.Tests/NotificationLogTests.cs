using AngleSharp.Dom;
using Bunit;
using FitLife.Authentication;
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
    private readonly FakeNotificationClient _notifications = new();

    public NotificationLogTests()
    {
        Services.AddSingleton<INotificationClient>(_notifications);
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
    public void NotificationLog_AsStaff_ShowsTheEntriesForAMemberId()
    {
        // Arrange: Admin is staff too, and Notification sends the newest first
        AddAuthorization().SetAuthorized("admin@fitlife.test").SetPolicies(FitLifePolicies.TraenerOrAdmin);
        _notifications.Entries =
        [
            new NotificationResponse(
                "notification-1", "member-1", "ReservationMade", "Du har fået en plads på Hold.", new DateTimeOffset(2026, 11, 30, 9, 5, 0, TimeSpan.Zero)),
            new NotificationResponse(
                "notification-2", "member-1", "MembershipPaused", "Dit medlemskab er sat på pause.", new DateTimeOffset(2026, 11, 29, 14, 30, 0, TimeSpan.Zero)),
        ];
        IRenderedComponent<NotificationLog> cut = Render<NotificationLog>();

        // Act
        cut.Find("#member-id").Change("member-1");
        cut.Find("form.notification-log-form").Submit();

        // Assert
        Assert.That(_notifications.MemberId, Is.EqualTo("member-1"));
        Assert.That(_notifications.AccessToken, Is.Null, "staff read with the cookie's own token");
        IElement[] rows = [.. cut.FindAll("table.notification-log tbody tr")];
        Assert.That(rows.Count, Is.EqualTo(2));
        Assert.That(rows[0].QuerySelector(".notification-kind")?.TextContent, Is.EqualTo("ReservationMade"));
        Assert.That(rows[0].QuerySelector(".notification-time")?.TextContent, Is.EqualTo("30-11-2026 09:05"));
        Assert.That(rows[0].QuerySelector(".notification-text")?.TextContent, Is.EqualTo("Du har fået en plads på Hold."));
        Assert.That(rows[1].QuerySelector(".notification-kind")?.TextContent, Is.EqualTo("MembershipPaused"));
        Assert.That(rows[1].QuerySelector(".notification-time")?.TextContent, Is.EqualTo("29-11-2026 14:30"));
    }

    [Test]
    public void NotificationLog_WithNoEntries_ShowsTheEmptySentence()
    {
        // Arrange
        AddAuthorization().SetAuthorized("traener@fitlife.test").SetPolicies(FitLifePolicies.TraenerOrAdmin);
        _notifications.Entries = [];
        IRenderedComponent<NotificationLog> cut = Render<NotificationLog>();

        // Act
        cut.Find("#member-id").Change("member-1");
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
        cut.Find("#member-id").Change("member-1");
        cut.Find("form.notification-log-form").Submit();

        // Assert: the sentence and nothing from the error
        Assert.That(cut.Find("[role=alert]").TextContent.Trim(), Is.EqualTo(ErrorSentences.Generic));
        Assert.That(cut.FindAll("table.notification-log"), Is.Empty);
        Assert.That(cut.Markup, Does.Not.Contain("500").And.Not.Contain("Exception"));
    }
}
