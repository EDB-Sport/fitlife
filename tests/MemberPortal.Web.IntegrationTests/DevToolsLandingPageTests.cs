using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using NUnit.Framework;

namespace MemberPortal.Web.IntegrationTests;

/// <summary>The local status page at the front page, behind the DevTools:Enabled setting (issue #713).</summary>
[TestFixture]
public sealed class DevToolsLandingPageTests
{
    [Test]
    public async Task Root_WithDevToolsEnabled_ShowsTheStatusPage()
    {
        // Arrange
        using var factory = new DevToolsFactory();
        using HttpClient client = factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.GetAsync(new Uri("/", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        string content = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        Assert.That(content, Does.Contain("Systemstatus"));
        Assert.That(content, Does.Not.Contain("Velkommen til FitLife Digital"));
    }

    [Test]
    public async Task Root_WithoutDevTools_ShowsTheHomePage()
    {
        // Arrange: the setting is off by default, so the plain factory has it off
        using var factory = new WebApplicationFactory<Program>();
        using HttpClient client = factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.GetAsync(new Uri("/", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        string content = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        Assert.That(content, Does.Contain("Velkommen til FitLife Digital"));
        Assert.That(content, Does.Not.Contain("Systemstatus"));
    }

    [Test]
    public async Task Status_WithoutDevTools_Returns404()
    {
        // Arrange: the page is routed at /status in every environment, so the 404 is what keeps it out of Azure
        using var factory = new WebApplicationFactory<Program>();
        using HttpClient client = factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.GetAsync(new Uri("/status", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [TestCase("/status/")]
    [TestCase("/STATUS")]
    [TestCase("/Status/")]
    public async Task Status_WithoutDevToolsUnderAnotherSpelling_Returns404(string path)
    {
        // Arrange: a trailing slash or other casing reaches the same route, so the guard must catch it too (#839)
        using var factory = new WebApplicationFactory<Program>();
        using HttpClient client = factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.GetAsync(new Uri(path, UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [TestCase("/status")]
    [TestCase("/status/")]
    public async Task Status_WithDevToolsEnabled_ShowsTheStatusPage(string path)
    {
        // Arrange
        using var factory = new DevToolsFactory();
        using HttpClient client = factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.GetAsync(new Uri(path, UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        string content = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        Assert.That(content, Does.Contain("Systemstatus"));
    }

    private sealed class DevToolsFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("DevTools:Enabled", "true");
        }
    }
}
