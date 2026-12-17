using System.Net;
using FitLife.Authentication;
using MemberPortal.Web.Clients.Booking;
using NUnit.Framework;

namespace MemberPortal.Web.IntegrationTests;

/// <summary><c>/personale/mine-tider</c> has the same policy as <c>/personale/hold</c> (#1143), and its two forms post through the real pipeline (#1144).</summary>
public partial class StaffClassSessionsTests
{
    private const string MyTimes = "/personale/mine-tider";

    [Test]
    public async Task MyClassSessions_AsAMember_RedirectsToIngenAdgang()
    {
        // Arrange
        using HttpResponseMessage logIn = await LogInAsync(FitLifeRoles.Medlem).ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await _client.GetAsync(new Uri(MyTimes, UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(PortalForms.RedirectPath(_client, response), Is.EqualTo(PortalRoutes.AccessDenied));
    }

    [Test]
    public async Task MyClassSessions_AabnTider_WithTheFieldsTheBrowserSends_OpensTheTimes()
    {
        // Arrange
        using HttpResponseMessage logIn = await LogInAsync(FitLifeRoles.Traener).ConfigureAwait(false);

        // Act: the inputs' names as the page renders them, which is what a browser posts
        string answer = await PostMyTimesAsync(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["_handler"] = "aabn-tider",
            ["Fields.CenterId"] = First.CenterId.ToString(),
            ["Fields.InstructorName"] = "Louise",
            ["Fields.Day"] = "2026-12-04",
            ["Fields.From"] = "09:00",
            ["Fields.Until"] = "10:00",
        }).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(
                _factory.Booking.Scheduled.Select(request => request.StartsAt),
                Is.EqualTo(new[] { new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.FromHours(1)), new DateTimeOffset(2026, 12, 4, 9, 30, 0, TimeSpan.FromHours(1)) }));
            Assert.That(answer, Does.Contain("2 tider er åbnet."));
        });
    }

    [Test]
    public async Task MyClassSessions_Fjern_CancelsThatTime()
    {
        // Arrange
        using HttpResponseMessage logIn = await LogInAsync(FitLifeRoles.Traener).ConfigureAwait(false);

        // Act
        string answer = await PostMyTimesAsync(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["_handler"] = "fjern-tid",
            ["RemoveClassSessionId"] = Second.Id.ToString(),
        }).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_factory.Booking.Cancelled, Is.EqualTo(new[] { Second.Id }));
            Assert.That(answer, Does.Contain("Tiden er fjernet."));
        });
    }

    // The page's hidden fields, among them the antiforgery token, and the given ones
    private async Task<string> PostMyTimesAsync(Dictionary<string, string> given)
    {
        string page = await _client.GetStringAsync(new Uri(MyTimes, UriKind.Relative)).ConfigureAwait(false);
        Dictionary<string, string> fields = PortalForms.HiddenFields(page);
        foreach ((string name, string value) in given)
        {
            fields[name] = value;
        }

        using var form = new FormUrlEncodedContent(fields);
        using HttpResponseMessage response = await _client.PostAsync(new Uri(MyTimes, UriKind.Relative), form).ConfigureAwait(false);
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
    }

    /// <summary>The Træner leads no class session: the forms are on the page all the same.</summary>
    private sealed class FakeMyClassSessions : IMyClassSessionsClient
    {
        public Task<IReadOnlyList<MyClassSessionResponse>> GetMyClassSessionsAsync(CancellationToken cancellationToken)
        {
            return Task.FromResult<IReadOnlyList<MyClassSessionResponse>>([]);
        }
    }
}
