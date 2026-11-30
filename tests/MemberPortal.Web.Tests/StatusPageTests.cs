using AngleSharp.Dom;
using Bunit;
using MemberPortal.Web.Components.Pages;
using MemberPortal.Web.DevTools;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// The status page: one row per service, with its version, up or down, and the response time (#714, #716),
/// RabbitMQ's queues with their message and consumer counts (#715), and the feature progress from the generated
/// file (#723).
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class StatusPageTests : BunitContext
{
    private static readonly string[] UpAndDownRows = ["Booking | 0.1.0 | oppe | 12 ms", "Membership | 1.2.3 | nede | 1530 ms"];
    private static readonly string[] NoAnswerRows = ["Identity | – | nede | –"];
    private static readonly string[] Columns = ["Service", "Version", "Status", "Svartid"];
    private static readonly string[] QueueRowsWithCounts = ["booking.reservation-made | 3 | 1", "notification.reservation-made | 0 | 2"];
    private static readonly string[] MilestoneLines = ["M1: 2 åbne, 3 lukkede", "M2: 0 åbne, 1 lukkede"];

    private readonly FakeServiceStatusReader _reader = new();
    private readonly FakeQueueStatusReader _queueReader = new();
    private readonly string _featuresPath = Path.Combine(Path.GetTempPath(), $"fitlife-features-{Guid.NewGuid():N}.json");

    public StatusPageTests()
    {
        Services.AddSingleton<IServiceStatusReader>(_reader);
        Services.AddSingleton<IQueueStatusReader>(_queueReader);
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
    public void StatusPage_ShowsEachServiceWithItsVersionUpOrDownAndResponseTime()
    {
        // Arrange
        _reader.Statuses =
        [
            new ServiceStatus("Booking", IsUp: true, TimeSpan.FromMilliseconds(12.4), Version: "0.1.0"),
            new ServiceStatus("Membership", IsUp: false, TimeSpan.FromMilliseconds(1530), Version: "1.2.3"),
        ];

        // Act
        IRenderedComponent<StatusPage> cut = Render<StatusPage>();

        // Assert
        Assert.That(Rows(cut), Is.EqualTo(UpAndDownRows));
    }

    [Test]
    public void StatusPage_AServiceThatDoesNotAnswer_ShowsNedeWithoutAVersion()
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
        Assert.That(cut.FindAll("#services thead th").Select(header => header.TextContent), Is.EqualTo(Columns));
    }

    [Test]
    public void StatusPage_ShowsEachQueueWithMessagesAndConsumers()
    {
        // Arrange
        _queueReader.Queues =
        [
            new QueueStatus("booking.reservation-made", Messages: 3, Consumers: 1),
            new QueueStatus("notification.reservation-made", Messages: 0, Consumers: 2),
        ];

        // Act
        IRenderedComponent<StatusPage> cut = Render<StatusPage>();

        // Assert
        Assert.That(QueueRows(cut), Is.EqualTo(QueueRowsWithCounts));
    }

    [Test]
    public void StatusPage_WhenRabbitMqIsUnreachable_ShowsIkkeTilgaengelig()
    {
        // Arrange
        _queueReader.Queues = null;

        // Act
        IRenderedComponent<StatusPage> cut = Render<StatusPage>();

        // Assert
        Assert.That(cut.Find("#rabbitmq-queues").TextContent, Does.Contain("ikke tilgængelig"));
        Assert.That(cut.FindAll("#rabbitmq-queues tbody tr"), Is.Empty);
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

    [Test]
    public void StatusPage_WithIssuesWithoutAMilestone_ShowsThemLikeAMilestone()
    {
        // Arrange: the script's last entry for the open issues without a milestone (#821)
        File.WriteAllText(_featuresPath, """
            {
              "milestones": [
                {"title": "Uden milestone", "open": 2, "closed": 0, "issues": [{"number": 13, "title": "Loose"}]}
              ]
            }
            """);

        // Act
        IRenderedComponent<StatusPage> cut = Render<StatusPage>();

        // Assert
        cut.WaitForAssertion(() => Assert.That(
            cut.Find(".feature-status li").TextContent.Trim(),
            Is.EqualTo("Uden milestone: 2 åbne, 0 lukkede")));
    }

    private static string[] Rows(IRenderedComponent<StatusPage> cut)
    {
        return [.. cut.FindAll("tbody tr").Select(Row)];
    }

    private static string[] QueueRows(IRenderedComponent<StatusPage> cut)
    {
        return [.. cut.FindAll("#rabbitmq-queues tbody tr").Select(Row)];
    }

    private static string Row(IElement row)
    {
        return string.Join(" | ", row.Children.Select(cell => cell.TextContent.Trim()));
    }
}
