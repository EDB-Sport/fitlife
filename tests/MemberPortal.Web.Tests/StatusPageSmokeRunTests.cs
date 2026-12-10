using AngleSharp.Dom;
using Bunit;
using MemberPortal.Web.Components.Pages;
using MemberPortal.Web.DevTools;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// The status page's smoke collection line (#724): the command `docker compose run --rm newman`, and a link to the
/// HTML report it writes once that exists. That the how-to-run box shows the command is in <see cref="StatusPageTests"/>.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class StatusPageSmokeRunTests : BunitContext
{
    private const string Command = "cd deploy/compose && docker compose run --rm newman";
    private const string Note = "Rapporten kan åbnes uden log-ind. Den udelader headere og bodies, så der står ingen adgangskoder eller tokens i den, men den er kun til et lokalt miljø med opdigtede adgangskoder.";
    private static readonly string[] ReportLink = ["Rapport fra smoke-samlingen | /status/newman-rapport"];

    private readonly string _reportPath = Path.Combine(Path.GetTempPath(), $"fitlife-newman-{Guid.NewGuid():N}.html");

    public StatusPageSmokeRunTests()
    {
        Services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                [NewmanReport.PathConfigurationKey] = _reportPath,
            })
            .Build());
    }

    [TearDown]
    public void DeleteTheReport()
    {
        File.Delete(_reportPath);
    }

    [Test]
    public void StatusPage_SmokeRun_SaysWhoCanOpenTheReportAndWhatItLeavesOut()
    {
        // Act (#952): the report is served without a log-in
        IRenderedComponent<SmokeRun> cut = Render<SmokeRun>();

        // Assert
        Assert.That(cut.Find("#smoke-run .smoke-run-note").TextContent.Trim(), Is.EqualTo(Note));
    }

    [Test]
    public void StatusPage_WithAReport_LinksIt()
    {
        // Arrange: `docker compose run --rm newman` has written the report
        File.WriteAllText(_reportPath, "<html></html>");

        // Act
        IRenderedComponent<SmokeRun> cut = Render<SmokeRun>();

        // Assert
        Assert.That(CommandText(cut), Is.EqualTo(Command));
        Assert.That(cut.FindAll("#smoke-run a").Select(LinkAndAddress), Is.EqualTo(ReportLink));
    }

    [Test]
    public void StatusPage_WithoutAReport_ShowsOnlyTheCommand()
    {
        // Act: no report, as before the first run
        IRenderedComponent<SmokeRun> cut = Render<SmokeRun>();

        // Assert
        Assert.That(CommandText(cut), Is.EqualTo(Command));
        Assert.That(cut.FindAll("#smoke-run a"), Is.Empty);
    }

    private static string CommandText(IRenderedComponent<SmokeRun> cut)
    {
        return string.Join(' ', cut.Find("#smoke-run pre code").TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    private static string LinkAndAddress(IElement link)
    {
        return $"{link.TextContent.Trim()} | {link.GetAttribute("href")}";
    }
}
