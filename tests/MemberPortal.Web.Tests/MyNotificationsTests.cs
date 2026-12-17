using AngleSharp.Dom;
using Bunit;
using FitLife.Authentication;
using MemberPortal.Web.Clients.Notification;
using MemberPortal.Web.Components.Pages.Notifications;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// The page <c>/mine-beskeder</c> (#1028): the logged-in member's own notifications, newest first, with the data, empty
/// and failed states. The real <c>[Authorize(Policy = Medlem)]</c> gate is in the integration tests, because only the real
/// pipeline reads it.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class MyNotificationsTests : BunitContext
{
    private readonly FakeNotificationClient _notifications = new();

    public MyNotificationsTests()
    {
        Services.AddSingleton<INotificationClient>(_notifications);
    }

    [Test]
    public void MyNotifications_WithEntries_ShowsEachTextAndWhenItWasSent()
    {
        // Arrange: Notification sends the newest first, and the page keeps that order
        AddAuthorization().SetAuthorized("medlem@fitlife.test").SetRoles(FitLifeRoles.Medlem);
        _notifications.Entries =
        [
            new NotificationResponse(
                "notification-1", "member-1", "MembershipPaused", "Dit medlemskab er sat på pause.", new DateTimeOffset(2026, 12, 2, 8, 0, 0, TimeSpan.FromHours(1))),
            new NotificationResponse(
                "notification-2", "member-1", "ReservationMade", "Din booking er bekræftet.", new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.FromHours(1))),
        ];

        // Act
        IRenderedComponent<MyNotifications> cut = Render<MyNotifications>();

        // Assert: the shared heading and date format, and no English event type
        Assert.That(cut.Find("h1").TextContent, Is.EqualTo(NotificationTexts.Heading));
        IElement[] rows = [.. cut.FindAll("ul.notifications li")];
        Assert.Multiple(() =>
        {
            Assert.That(rows, Has.Length.EqualTo(2));
            Assert.That(rows[0].QuerySelector("time")?.TextContent, Is.EqualTo("02-12-2026 08:00"));
            Assert.That(rows[0].QuerySelector(".notification-text")?.TextContent, Is.EqualTo("Dit medlemskab er sat på pause."));
            Assert.That(rows[1].QuerySelector("time")?.TextContent, Is.EqualTo("01-12-2026 08:00"));
            Assert.That(_notifications.MineCalls, Is.EqualTo(1));
        });
    }

    [Test]
    public void MyNotifications_WithNoEntries_ShowsTheEmptySentence()
    {
        // Arrange: a member who has got nothing
        AddAuthorization().SetAuthorized("medlem@fitlife.test").SetRoles(FitLifeRoles.Medlem);
        _notifications.Entries = [];

        // Act
        IRenderedComponent<MyNotifications> cut = Render<MyNotifications>();

        // Assert
        Assert.That(cut.Find("p.text-muted").TextContent, Is.EqualTo(NotificationTexts.NoNotifications));
        Assert.That(cut.FindAll("ul.notifications"), Is.Empty);
    }

    [Test]
    public void MyNotifications_WhenNotificationIsUnreachable_ShowsTheSentence()
    {
        // Arrange
        AddAuthorization().SetAuthorized("medlem@fitlife.test").SetRoles(FitLifeRoles.Medlem);
        _notifications.Failure = new NotificationUnavailableException("Notification answered 500: System.InvalidOperationException");

        // Act
        IRenderedComponent<MyNotifications> cut = Render<MyNotifications>();

        // Assert: the sentence and nothing from the error
        Assert.That(cut.Find("[role=alert]").TextContent.Trim(), Is.EqualTo(NotificationTexts.Unavailable));
        Assert.That(cut.FindAll("ul.notifications"), Is.Empty);
        Assert.That(VisibleText.Of(cut.Markup), Does.Not.Contain("500").And.Not.Contain("Exception"));
    }

    [Test]
    public void MyNotifications_FromAPersonalTrainer_SaysWhoSentIt()
    {
        // Arrange: a Notifikation the member's personlige træner wrote (#1118), and one from FitLife's own events
        AddAuthorization().SetAuthorized("medlem@fitlife.test").SetRoles(FitLifeRoles.Medlem);
        _notifications.Entries =
        [
            new NotificationResponse(
                "trainer-notification:1:member-1", "member-1", "TrainerNotification", "Husk vand.", new DateTimeOffset(2026, 12, 9, 9, 0, 0, TimeSpan.FromHours(1)), Guid.NewGuid().ToString()),
            new NotificationResponse(
                "notification-2", "member-1", "ReservationMade", "Din booking er bekræftet.", new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.FromHours(1))),
        ];

        // Act
        IRenderedComponent<MyNotifications> cut = Render<MyNotifications>();

        // Assert
        IElement[] rows = [.. cut.FindAll("ul.notifications li")];
        Assert.Multiple(() =>
        {
            Assert.That(rows[0].QuerySelector(".notification-sender")?.TextContent, Is.EqualTo(NotificationTexts.FromYourTrainer));
            Assert.That(rows[1].QuerySelector(".notification-sender"), Is.Null);
        });
    }
}
