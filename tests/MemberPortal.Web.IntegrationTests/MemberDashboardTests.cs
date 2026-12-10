using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using NUnit.Framework;

namespace MemberPortal.Web.IntegrationTests;

/// <summary>The front page is the member's dashboard only with a log-in (#735); without one it stays the home page.</summary>
[TestFixture]
public sealed class MemberDashboardTests
{
    [Test]
    public async Task Root_WhenLoggedOut_ShowsTheHomePage()
    {
        // Arrange: no cookie, and DevTools off, as in Azure
        using var factory = new WebApplicationFactory<Program>();
        using HttpClient client = factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.GetAsync(new Uri("/", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        string content = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(content, Does.Contain("Velkommen til FitLife Digital"));
            Assert.That(content, Does.Not.Contain("member-dashboard"));
        });
    }
}
