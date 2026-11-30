using AngleSharp.Dom;
using Bunit;
using MemberPortal.Web.Components.Pages;
using MemberPortal.Web.DevTools;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>The status page: one row per service, with its version, up or down, and the response time (#714, #716).</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class StatusPageTests : BunitContext
{
    private static readonly string[] UpAndDownRows = ["Booking | 0.1.0 | oppe | 12 ms", "Membership | 1.2.3 | nede | 1530 ms"];
    private static readonly string[] NoAnswerRows = ["Identity | – | nede | –"];
    private static readonly string[] Columns = ["Service", "Version", "Status", "Svartid"];

    private readonly FakeServiceStatusReader _reader = new();

    public StatusPageTests()
    {
        Services.AddSingleton<IServiceStatusReader>(_reader);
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
        Assert.That(cut.FindAll("thead th").Select(header => header.TextContent), Is.EqualTo(Columns));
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
