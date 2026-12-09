using FitLife.Authentication;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Notification;
using MemberPortal.Web.Clients.Training;
using NUnit.Framework;

namespace MemberPortal.Web.IntegrationTests;

/// <summary>
/// The form for a Notifikation on <c>/personale/pt-forloeb</c> (#1118) through the real pipeline: it posts with the
/// antiforgery token and the field names the browser sends, and reaches Notification with the member and the text.
/// </summary>
public sealed partial class TrainingProgramPagesTests
{
    [Test]
    public async Task StaffPage_SendNotification_WithTheFieldsTheBrowserSends_SendsItToTheMember()
    {
        // Arrange
        const string form = "send-notifikation";
        _factory.Training.Programs = [new TrainingProgramResponse(AnnaMember, Guid.NewGuid(), new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero), [], Active: true)];
        using HttpResponseMessage logIn = await LogInAsync(FitLifeRoles.Traener).ConfigureAwait(false);

        // Act
        string answer = await PostStaffPageAsync(form, page => new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [PortalForms.FieldName(page, form, "notification-member")] = AnnaMember.ToString(),
            [PortalForms.FieldName(page, form, "notification-text")] = "Husk vand før træningen.",
        }).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_factory.Notifications.Sent, Is.EqualTo(new (Guid?, string)[] { (AnnaMember, "Husk vand før træningen.") }));
            Assert.That(answer, Does.Contain("Notifikationen er sendt til 1 medlem."));
        });
    }

    /// <summary>Notification for the staff page: records each send and answers that it went to one member.</summary>
    private sealed class FakeNotification : INotificationClient
    {
        public List<(Guid? MemberId, string Text)> Sent { get; } = [];

        public Task<IReadOnlyList<NotificationResponse>> GetForMemberAsync(string memberId, string? accessToken, CancellationToken cancellationToken)
        {
            return Task.FromResult<IReadOnlyList<NotificationResponse>>([]);
        }

        public Task<IReadOnlyList<NotificationResponse>> GetMineAsync(CancellationToken cancellationToken)
        {
            return Task.FromResult<IReadOnlyList<NotificationResponse>>([]);
        }

        public Task<ClientResult<int>> SendFromTrainerAsync(Guid? memberId, string text, CancellationToken cancellationToken)
        {
            Sent.Add((memberId, text));
            return Task.FromResult(ClientResult.Ok(1));
        }
    }
}
