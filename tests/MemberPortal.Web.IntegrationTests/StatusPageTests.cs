using System.Net;
using System.Text.RegularExpressions;
using MemberPortal.Web.DevTools;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.IntegrationTests;

/// <summary>
/// The status page in the real portal (#714): it reads the health addresses in <c>DevTools:HealthUrls</c> over HTTP and
/// renders the answer on the server.
/// </summary>
[TestFixture]
public sealed partial class StatusPageTests
{
    // Nothing listens on port 1, so the connection is refused
    private const string NobodyThere = "http://127.0.0.1:1/health";

    [Test]
    public async Task StatusPage_ShowsEachServiceUpOrDownWithItsResponseTime()
    {
        // Arrange: one service that answers on a real port, and one that is not there
        await using WebApplication service = await StartHealthyServiceAsync().ConfigureAwait(false);
        using var factory = new DevToolsFactory(("Booking", $"{service.Urls.Single()}/health"), ("Identity", NobodyThere));
        using HttpClient client = factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.GetAsync(new Uri("/status", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        string[] rows = Rows(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.That(rows, Has.Length.EqualTo(2));
        Assert.That(rows[0], Does.Match(@"^Booking \| 9\.9\.9 \| oppe \| \d+ ms$"));
        Assert.That(rows[1], Does.StartWith("Identity | – | nede | "));
    }

    [Test]
    public async Task StatusPage_AServiceThatDoesNotAnswer_ShowsNede()
    {
        // Arrange
        using var factory = new DevToolsFactory(("Identity", NobodyThere));
        using HttpClient client = factory.CreateClient();

        // Act: the front page is the status page with the setting on (#713)
        using HttpResponseMessage response = await client.GetAsync(new Uri("/", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        string[] rows = Rows(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.That(rows, Has.Length.EqualTo(1));
        Assert.That(rows[0], Does.StartWith("Identity | – | nede | "));
    }

    [Test]
    public void ServiceStatusReader_WithDevToolsEnabled_IsRegistered()
    {
        // Arrange
        using var factory = new DevToolsFactory();
        using IServiceScope scope = factory.Services.CreateScope();

        // Act
        IServiceStatusReader? reader = scope.ServiceProvider.GetService<IServiceStatusReader>();

        // Assert
        Assert.That(reader, Is.Not.Null);
    }

    [Test]
    public void ServiceStatusReader_WithoutDevTools_IsNotRegistered()
    {
        // Arrange: the setting is off by default
        using var factory = new WebApplicationFactory<Program>();
        using IServiceScope scope = factory.Services.CreateScope();

        // Act
        IServiceStatusReader? reader = scope.ServiceProvider.GetService<IServiceStatusReader>();

        // Assert
        Assert.That(reader, Is.Null);
    }

    private static async Task<WebApplication> StartHealthyServiceAsync()
    {
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0"); // a free port
        WebApplication service = builder.Build();
        service.MapGet("/health", () => Results.Json(new { status = "Healthy", version = "9.9.9" }));
        await service.StartAsync().ConfigureAwait(false);
        return service;
    }

    // The table's body rows as "cell | cell | cell"
    private static string[] Rows(string page)
    {
        string body = TableBody().Match(WebUtility.HtmlDecode(page)).Groups["content"].Value;
        return [.. TableRow().Matches(body).Select(row => Cells(row.Groups["content"].Value))];
    }

    private static string Cells(string row)
    {
        return string.Join(" | ", Tag().Split(row).Select(text => text.Trim()).Where(text => text.Length > 0));
    }

    [GeneratedRegex("<tbody[^>]*>(?<content>.*?)</tbody>", RegexOptions.Singleline | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex TableBody();

    [GeneratedRegex("<tr[^>]*>(?<content>.*?)</tr>", RegexOptions.Singleline | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex TableRow();

    [GeneratedRegex("<[^>]*>", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Tag();

    private sealed class DevToolsFactory(params (string Name, string Address)[] healthUrls) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("DevTools:Enabled", "true");
            foreach ((string name, string address) in healthUrls)
            {
                builder.UseSetting($"DevTools:HealthUrls:{name}", address);
            }
        }
    }
}
