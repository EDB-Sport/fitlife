using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using NUnit.Framework;

namespace MemberPortal.Web.IntegrationTests;

/// <summary>
/// The smoke collection's HTML report, which `docker compose run --rm newman` writes, served at the route the
/// status page links (#724). Under the status page's route, so it answers 404 where DevTools is off.
/// </summary>
[TestFixture]
public sealed class NewmanReportTests
{
    private static readonly Uri ReportRoute = new("/status/newman-rapport", UriKind.Relative);

    private readonly string _reportPath = Path.Combine(Path.GetTempPath(), $"fitlife-newman-{Guid.NewGuid():N}.html");

    [TearDown]
    public void DeleteTheReport()
    {
        File.Delete(_reportPath);
    }

    [Test]
    public async Task NewmanReport_WithTheFile_ServesItAsHtml()
    {
        // Arrange
        await File.WriteAllTextAsync(_reportPath, "<html><body>12 of 12 passed</body></html>").ConfigureAwait(false);
        using var factory = new DevToolsFactory(enabled: true, _reportPath);
        using HttpClient client = factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.GetAsync(ReportRoute).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("text/html"));
        Assert.That(await response.Content.ReadAsStringAsync().ConfigureAwait(false), Does.Contain("12 of 12 passed"));
    }

    [Test]
    public async Task NewmanReport_WithoutTheFile_Returns404()
    {
        // Arrange: Newman hasn't run yet
        using var factory = new DevToolsFactory(enabled: true, _reportPath);
        using HttpClient client = factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.GetAsync(ReportRoute).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task NewmanReport_WithoutDevTools_Returns404()
    {
        // Arrange: a report on disk, but DevTools off, as in Azure
        await File.WriteAllTextAsync(_reportPath, "<html></html>").ConfigureAwait(false);
        using var factory = new DevToolsFactory(enabled: false, _reportPath);
        using HttpClient client = factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.GetAsync(ReportRoute).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    private sealed class DevToolsFactory(bool enabled, string reportPath) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("DevTools:Enabled", enabled.ToString());
            builder.UseSetting("DevTools:NewmanReportPath", reportPath);
        }
    }
}
