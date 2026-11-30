using MemberPortal.Web.DevTools;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>The status page reads the feature status file that <c>tools/dev/feature-status.sh</c> generates (#723).</summary>
public sealed class FeatureStatusReaderTests
{
    private string _path = string.Empty;

    [SetUp]
    public void UseANewFile()
    {
        _path = Path.Combine(Path.GetTempPath(), $"fitlife-features-{Guid.NewGuid():N}.json");
    }

    [TearDown]
    public void RemoveTheFile()
    {
        File.Delete(_path);
    }

    [Test]
    public async Task ReadAsync_WithoutTheFile_ReturnsNull()
    {
        // Arrange: the setting names a file that does not exist
        FeatureStatusReader reader = Reader(_path);

        // Act
        FeatureStatus? status = await reader.ReadAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(status, Is.Null);
    }

    [Test]
    public async Task ReadAsync_WithoutTheSetting_ReturnsNull()
    {
        // Arrange
        var reader = new FeatureStatusReader(new ConfigurationBuilder().Build());

        // Act
        FeatureStatus? status = await reader.ReadAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(status, Is.Null);
    }

    [Test]
    public async Task ReadAsync_ReadsEachMilestoneWithItsCountsAndOpenIssues()
    {
        // Arrange
        await File.WriteAllTextAsync(_path, """
            {
              "milestones": [
                {
                  "title": "M1",
                  "open": 2,
                  "closed": 3,
                  "issues": [
                    {"number": 723, "title": "Feature status"},
                    {"number": 724, "title": "Status page"}
                  ]
                },
                {"title": "M2", "open": 0, "closed": 1, "issues": []}
              ]
            }
            """).ConfigureAwait(false);
        FeatureStatusReader reader = Reader(_path);

        // Act
        FeatureStatus? status = await reader.ReadAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        FeatureStatus featureStatus = status ?? throw new InvalidOperationException("Unreachable after the assertion.");
        Assert.That(
            featureStatus.Milestones.Select(milestone => (
                milestone.Title,
                milestone.Open,
                milestone.Closed,
                Issues: string.Join(",", milestone.Issues.Select(issue => $"{issue.Number} {issue.Title}")))),
            Is.EqualTo(new[]
            {
                ("M1", 2, 3, "723 Feature status,724 Status page"),
                ("M2", 0, 1, ""),
            }));
    }

    [Test]
    public async Task AddFeatureStatusReader_ReadsTheFileNamedByTheSetting()
    {
        // Arrange
        await File.WriteAllTextAsync(_path, """{"milestones":[]}""").ConfigureAwait(false);
        var services = new ServiceCollection();
        services.AddSingleton(Configuration(_path));
        services.AddFeatureStatusReader();
        using ServiceProvider provider = services.BuildServiceProvider();

        // Act
        FeatureStatus? status = await provider.GetRequiredService<IFeatureStatusReader>()
            .ReadAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        FeatureStatus featureStatus = status ?? throw new InvalidOperationException("Unreachable after the assertion.");
        Assert.That(featureStatus.Milestones, Is.Empty);
    }

    private static FeatureStatusReader Reader(string path)
    {
        return new FeatureStatusReader(Configuration(path));
    }

    private static IConfiguration Configuration(string path)
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(new[] { KeyValuePair.Create(FeatureStatusReader.FeatureStatusPathConfigurationKey, (string?)path) })
            .Build();
    }
}
