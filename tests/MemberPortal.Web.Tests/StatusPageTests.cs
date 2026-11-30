using AngleSharp.Dom;
using Bunit;
using MemberPortal.Web.Components.Pages;
using MemberPortal.Web.DevTools;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// The status page: one row per service, with its version, up or down, and the response time (#714, #716), and
/// RabbitMQ's queues with their message and consumer counts (#715).
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class StatusPageTests : BunitContext
{
    private static readonly string[] UpAndDownRows = ["Booking | 0.1.0 | oppe | 12 ms", "Membership | 1.2.3 | nede | 1530 ms"];
    private static readonly string[] NoAnswerRows = ["Identity | – | nede | –"];
    private static readonly string[] Columns = ["Service", "Version", "Status", "Svartid"];
    private static readonly string[] QueueRowsWithCounts = ["booking.reservation-made | 3 | 1", "notification.reservation-made | 0 | 2"];

    private readonly FakeServiceStatusReader _reader = new();
    private readonly FakeQueueStatusReader _queueReader = new();

    public StatusPageTests()
    {
        Services.AddSingleton<IServiceStatusReader>(_reader);
        Services.AddSingleton<IQueueStatusReader>(_queueReader);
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
