using System.Net;
using FitLife.Authentication;
using NUnit.Framework;

namespace MemberPortal.Web.IntegrationTests;

/// <summary><c>/personale/mine-tider</c> has the same policy as <c>/personale/hold</c> (#1143).</summary>
public partial class StaffClassSessionsTests
{
    [Test]
    public async Task MyClassSessions_AsAMember_RedirectsToIngenAdgang()
    {
        // Arrange
        using HttpResponseMessage logIn = await LogInAsync(FitLifeRoles.Medlem).ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await _client.GetAsync(new Uri("/personale/mine-tider", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(PortalForms.RedirectPath(_client, response), Is.EqualTo(PortalRoutes.AccessDenied));
    }
}
