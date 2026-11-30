using AngleSharp.Dom;
using Bunit;
using MemberPortal.Web.Components.Pages;
using MemberPortal.Web.DevTools;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// The status page: one row per service, up or down, with the response time (#714), and the feature progress from the
/// generated file (#723).
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class StatusPageTests : BunitContext
{
    private static readonly string[] UpAndDownRows = ["Booking | oppe | 12 ms", "Membership | nede | 1530 ms"];
    private static readonly string[] NoAnswerRows = ["Identity | nede | –"];
    private static readonly string[] Columns = ["Service", "Status", "Svartid"];
    private static readonly string[] MilestoneLines = ["M1: 2 åbne, 3 lukkede", "M2: 0 åbne, 1 lukkede"];

    private readonly FakeServiceStatusReader _reader = new();
    private readonly string _featuresPath = Path.Combine(Path.GetTempPath(), $"fitlife-features-{Guid.NewGuid():N}.json");

    public StatusPageTests()
    {
        Services.AddSingleton<IServiceStatusReader>(_reader);
        // The real reader and registration: the tests write (or don't write) the file the script generates
        Services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new[] { KeyValuePair.Create(FeatureStatusReader.FeatureStatusPathConfigurationKey, (string?)_featuresPath) })
            .Build());
        Services.AddFeatureStatusReader();
    }

    [TearDown]
    public void RemoveTheFeatureStatusFile()
    {
        File.Delete(_featuresPath);
    }

    [Test]
    public void StatusPage_ShowsEachServiceUpOrDownWithItsResponseTime()
    {
        // Arrange
        _reader.Statuses =
        [
            new ServiceStatus("Booking", IsUp: true, TimeSpan.FromMilliseconds(12.4)),
            new ServiceStatus("Membership", IsUp: false, TimeSpan.FromMilliseconds(1530)),
        ];

        // Act
        IRenderedComponent<StatusPage> cut = Render<StatusPage>();

        // Assert
        Assert.That(Rows(cut), Is.EqualTo(UpAndDownRows));
    }

    [Test]
    public void StatusPage_AServiceThatDoesNotAnswer_ShowsNede()
    {
        // Arrange
        _reader.Statuses = [new ServiceStatus("Identity", IsUp: false, ResponseTime: null)];

        // Act
        IRenderedComponent<StatusPage> cut = Render<StatusPage>();

        // Assert
        Assert.That(Rows(cut), Is.EqualTo(NoAnswerRows));
    }

    [Test]
    public void StatusPage_NamesItsColumns()
    {
        // Act
        IRenderedComponent<StatusPage> cut = Render<StatusPage>();

        // Assert
        Assert.That(cut.FindAll("thead th").Select(header => header.TextContent), Is.EqualTo(Columns));
    }

    [Test]
    public void StatusPage_WithoutTheFile_SaysNotGenerated()
    {
        // Act: the reader's setting names a file that was never generated
        IRenderedComponent<StatusPage> cut = Render<StatusPage>();

        // Assert
        Assert.That(cut.Find(".feature-status-empty").TextContent.Trim(), Is.EqualTo("ikke genereret"));
    }

    [Test]
    public void StatusPage_WithAFile_ShowsOneLinePerMilestone()
    {
        // Arrange
        File.WriteAllText(_featuresPath, """
            {
              "milestones": [
                {"title": "M1", "open": 2, "closed": 3, "issues": [{"number": 723, "title": "Feature status"}]},
                {"title": "M2", "open": 0, "closed": 1, "issues": []}
              ]
            }
            """);

        // Act
        IRenderedComponent<StatusPage> cut = Render<StatusPage>();

        // Assert: the reader reads the file asynchronously, so the page re-renders when it answers
        cut.WaitForAssertion(() => Assert.That(
            cut.FindAll(".feature-status li").Select(line => line.TextContent.Trim()),
            Is.EqualTo(MilestoneLines)));
    }

    private static string[] Rows(IRenderedComponent<StatusPage> cut)
    {
        return [.. cut.FindAll("tbody tr").Select(Row)];
    }

    private static string Row(IElement row)
    {
        return string.Join(" | ", row.Children.Select(cell => cell.TextContent.Trim()));
    }
}
