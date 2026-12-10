extern alias notification;

using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using FitLife.Contracts.Testing;
using FitLife.Messaging.Events;
using Microsoft.Extensions.DependencyInjection;
using notification::NotificationService.Models;
using notification::NotificationService.Repositories;

namespace FitLife.Flows.IntegrationTests;

/// <summary>
/// Membership → Notification (#1081): each of Membership's four events a member is told about makes Notification store the
/// member's notification, over the real RabbitMQ. The message Membership publishes is checked against its schema in
/// <c>contracts/events/</c>. The 7 days of the payment deadline are a fake clock's.
/// </summary>
public sealed class MembershipEventsToNotificationFlowTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    [Test]
    public async Task PaymentFailed_FromMembership_MakesNotificationStoreTheMembersNotification()
    {
        // Arrange: a member's first fee is declined
        using var memberships = new MembershipHost { AcceptsCharges = false };
        await memberships.CreateDatabaseUserAsync().ConfigureAwait(false);
        using var notifications = new NotificationHost();
        await notifications.StartConsumingMembershipEventsAsync(Timeout).ConfigureAwait(false);
        using HttpClient member = MemberSteps.MemberOf(memberships);
        EventSpy published = await EventSpy.ListenAsync(PaymentFailed.RoutingKey).ConfigureAwait(false);
        await using ConfiguredAsyncDisposable disposesPublished = published.ConfigureAwait(false);

        // Act
        Guid memberId = await MemberSteps.JoinAsync(member).ConfigureAwait(false);

        // Assert
        string message = await published.FirstAsync(Timeout).ConfigureAwait(false);
        Assert.That(EventSchemas.Validate(PaymentFailed.RoutingKey, message), Is.Empty);
        await AssertStoredAsync(notifications, memberId, nameof(PaymentFailed), lines: 1).ConfigureAwait(false);
    }

    [Test]
    public async Task MembershipPaused_FromMembership_MakesNotificationStoreTheMembersNotification()
    {
        // Arrange: a member whose first fee was paid
        using var memberships = new MembershipHost();
        await memberships.CreateDatabaseUserAsync().ConfigureAwait(false);
        using var notifications = new NotificationHost();
        await notifications.StartConsumingMembershipEventsAsync(Timeout).ConfigureAwait(false);
        using HttpClient member = MemberSteps.MemberOf(memberships);
        Guid memberId = await MemberSteps.JoinAsync(member).ConfigureAwait(false);
        EventSpy published = await EventSpy.ListenAsync(MembershipPaused.RoutingKey).ConfigureAwait(false);
        await using ConfiguredAsyncDisposable disposesPublished = published.ConfigureAwait(false);
        var today = DateOnly.FromDateTime(TimeProvider.System.GetUtcNow().UtcDateTime);
        DateOnly from = new DateOnly(today.Year, today.Month, 1).AddMonths(1); // whole months from next month (#1108)

        // Act
        using HttpResponseMessage response = await member.PutAsJsonAsync(new Uri("/members/me/pause", UriKind.Relative), new { from, to = from.AddMonths(1).AddDays(-1) }).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        string message = await published.FirstAsync(Timeout).ConfigureAwait(false);
        Assert.That(EventSchemas.Validate(MembershipPaused.RoutingKey, message), Is.Empty);
        await AssertStoredAsync(notifications, memberId, nameof(MembershipPaused), lines: 1).ConfigureAwait(false);
    }

    [Test]
    public async Task MembershipCancelled_FromMembership_MakesNotificationStoreTheMembersNotification()
    {
        // Arrange: a member whose first fee was paid
        using var memberships = new MembershipHost();
        await memberships.CreateDatabaseUserAsync().ConfigureAwait(false);
        using var notifications = new NotificationHost();
        await notifications.StartConsumingMembershipEventsAsync(Timeout).ConfigureAwait(false);
        using HttpClient member = MemberSteps.MemberOf(memberships);
        Guid memberId = await MemberSteps.JoinAsync(member).ConfigureAwait(false);
        EventSpy published = await EventSpy.ListenAsync(MembershipCancelled.RoutingKey).ConfigureAwait(false);
        await using ConfiguredAsyncDisposable disposesPublished = published.ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await member.PostAsync(new Uri("/members/me/cancellation", UriKind.Relative), content: null).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        string message = await published.FirstAsync(Timeout).ConfigureAwait(false);
        Assert.That(EventSchemas.Validate(MembershipCancelled.RoutingKey, message), Is.Empty);
        await AssertStoredAsync(notifications, memberId, nameof(MembershipCancelled), lines: 1).ConfigureAwait(false);
    }

    [Test]
    public async Task PaymentDeadlinePassed_FromMembership_MakesNotificationStoreTheMembersNotification()
    {
        // Arrange: a member whose first fee was declined has Betaling mangler; that gave a PaymentFailed notification already
        using var memberships = new MembershipHost { AcceptsCharges = false };
        await memberships.CreateDatabaseUserAsync().ConfigureAwait(false);
        using var notifications = new NotificationHost();
        await notifications.StartConsumingMembershipEventsAsync(Timeout).ConfigureAwait(false);
        using HttpClient member = MemberSteps.MemberOf(memberships);
        Guid memberId = await MemberSteps.JoinAsync(member).ConfigureAwait(false);
        EventSpy published = await EventSpy.ListenAsync(PaymentDeadlinePassed.RoutingKey).ConfigureAwait(false);
        await using ConfiguredAsyncDisposable disposesPublished = published.ConfigureAwait(false);

        // Act: Membership's deadline run, 8 days on: past the 7 days, whichever day of the clock the join fell on
        await memberships.AnnouncePaymentDeadlinesAsync(TimeProvider.System.GetUtcNow().AddDays(8)).ConfigureAwait(false);

        // Assert
        string message = await published.FirstAsync(Timeout).ConfigureAwait(false);
        Assert.That(EventSchemas.Validate(PaymentDeadlinePassed.RoutingKey, message), Is.Empty);
        await AssertStoredAsync(notifications, memberId, nameof(PaymentDeadlinePassed), lines: 2).ConfigureAwait(false);
    }

    /// <summary>Waits until Notification has logged the member's notifications, then checks the one of the event.</summary>
    private static async Task AssertStoredAsync(NotificationHost notifications, Guid memberId, string kind, int lines)
    {
        await notifications.Logs.WaitForAsync($"Notification to member {memberId}:", Timeout, lines).ConfigureAwait(false);
        using IServiceScope scope = notifications.Services.CreateScope();
        IReadOnlyList<Notification> stored = await scope.ServiceProvider.GetRequiredService<INotificationRepository>()
            .ListForMemberAsync(memberId.ToString(), CancellationToken.None).ConfigureAwait(false);
        Notification received = stored.Single(notification => string.Equals(notification.Kind, kind, StringComparison.Ordinal));
        Assert.That(received.MemberId, Is.EqualTo(memberId.ToString()));
    }
}
