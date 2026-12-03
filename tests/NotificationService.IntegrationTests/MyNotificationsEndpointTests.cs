using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using FitLife.Authentication;
using Microsoft.Extensions.DependencyInjection;
using NotificationService.Models;
using NotificationService.Repositories;

namespace NotificationService.IntegrationTests;

/// <summary>
/// <c>GET /notifications/mine</c> (#1028): the member behind the token's account reads their own notifications, newest
/// first; an account that isn't a member gets an empty list, and a staff-only account is refused.
/// </summary>
public sealed class MyNotificationsEndpointTests
{
    private readonly NotificationServiceFactory _factory = new();

    [OneTimeTearDown]
    public async Task Stop()
    {
        await _factory.DisposeAsync().ConfigureAwait(false);
    }

    [Test]
    public async Task GetMyNotifications_WithoutAToken_Returns401()
    {
        // Arrange
        using HttpClient client = _factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.GetAsync(new Uri("/notifications/mine", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [TestCase(FitLifeRoles.Traener)]
    [TestCase(FitLifeRoles.Admin)]
    public async Task GetMyNotifications_WithOnlyAStaffRole_Returns403(string role)
    {
        // Arrange: a staff-only account is no Medlem
        using HttpClient client = ClientWith(Guid.NewGuid(), role);

        // Act
        using HttpResponseMessage response = await client.GetAsync(new Uri("/notifications/mine", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task GetMyNotifications_WithRoleMedlem_ReturnsOnlyTheCallersNotificationsNewestFirst()
    {
        // Arrange: two notifications to the token's member, the older stored first, and one to someone else
        var accountId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        _factory.Membership.MemberIds[accountId] = memberId;
        string member = memberId.ToString();
        var older = new Notification("older-" + member, member, "ReservationMade", "Din booking er bekræftet.", new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero));
        var newer = new Notification("newer-" + member, member, "MembershipPaused", "Dit medlemskab er sat på pause.", new DateTimeOffset(2026, 12, 2, 8, 0, 0, TimeSpan.Zero));
        var someoneElses = new Notification("other-" + member, Guid.NewGuid().ToString(), "ReservationMade", "Ikke din.", new DateTimeOffset(2026, 12, 3, 8, 0, 0, TimeSpan.Zero));
        using HttpClient client = ClientWith(accountId, FitLifeRoles.Medlem);
        INotificationRepository notifications = _factory.Services.GetRequiredService<INotificationRepository>();
        foreach (Notification notification in new[] { older, newer, someoneElses })
        {
            await notifications.TryAddAsync(notification, CancellationToken.None).ConfigureAwait(false);
        }

        // Act
        using HttpResponseMessage response = await client.GetAsync(new Uri("/notifications/mine", UriKind.Relative)).ConfigureAwait(false);

        // Assert: the caller's two, the newest first, and Membership was asked with the caller's own account and token
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(_factory.Membership.AskedAccountId, Is.EqualTo(accountId));
            Assert.That(_factory.Membership.AskedBearerToken, Is.Not.Null.And.Not.Empty);
        });
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        JsonElement[] items = [.. body.RootElement.EnumerateArray()];
        Assert.That(items.Select(item => item.GetProperty("id").GetString()), Is.EqualTo(new[] { newer.Id, older.Id }));
        Assert.That(items.Select(item => item.GetProperty("memberId").GetString()), Is.All.EqualTo(member));
    }

    [Test]
    public async Task GetMyNotifications_AnAccountThatIsNotAMember_ReturnsAnEmptyList()
    {
        // Arrange: Membership answers 404 for the token's account
        using HttpClient client = ClientWith(Guid.NewGuid(), FitLifeRoles.Medlem);

        // Act
        using HttpResponseMessage response = await client.GetAsync(new Uri("/notifications/mine", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await response.Content.ReadAsStringAsync().ConfigureAwait(false), Is.EqualTo("[]"));
    }

    [Test]
    public async Task GetMyNotifications_WhenMembershipIsUnavailable_Returns503WithTheCode()
    {
        // Arrange: Membership gives no usable answer for the token's account
        var accountId = Guid.NewGuid();
        _factory.Membership.UnavailableFor.Add(accountId);
        using HttpClient client = ClientWith(accountId, FitLifeRoles.Medlem);

        // Act
        using HttpResponseMessage response = await client.GetAsync(new Uri("/notifications/mine", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.Multiple(() =>
        {
            Assert.That(body.RootElement.GetProperty("status").GetInt32(), Is.EqualTo(503));
            Assert.That(body.RootElement.GetProperty("code").GetString(), Is.EqualTo("MembershipUnavailable"));
        });
    }

    private HttpClient ClientWith(Guid accountId, string role)
    {
        HttpClient client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestTokens.For(accountId, role));
        return client;
    }
}
