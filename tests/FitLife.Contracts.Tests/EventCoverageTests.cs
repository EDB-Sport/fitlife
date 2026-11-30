using FitLife.Contracts.Testing;

namespace FitLife.Contracts.Tests;

/// <summary>
/// Every event in contracts/events/ has a producer and a consumer in src/ and a row in section 5 of the context map
/// (#701). A new event without one of the three fails here by name.
/// </summary>
public sealed class EventCoverageTests
{
    private const string Schema = "seat-released.schema.json";

    private const string Producer = """
        using FitLife.Messaging.Events;
        await events.PublishAsync(new SeatReleased(id), cancellationToken);
        """;

    private const string AliasedProducer = """
        using SeatReleasedEvent = FitLife.Messaging.Events.SeatReleased;
        await events.PublishAsync(new SeatReleasedEvent(id), cancellationToken);
        """;

    private const string Consumer = """builder.Services.AddEventConsumer<SeatReleased>("notification");""";

    private const string Map = """
        ## 5. Events that cross a context boundary

        | Event (past tense) | Published by |
        |---|---|
        | `SeatReleased` | Booking |

        ## 6. Decisions
        """;

    [TestCase(Producer)]
    [TestCase(AliasedProducer)]
    public void Gaps_OfAnEventWithAProducerAConsumerAndARow_AreNone(string producer)
    {
        // Act
        IReadOnlyList<string> gaps = EventCoverage.Gaps([Schema], [producer, Consumer], Map);

        // Assert
        Assert.That(gaps, Is.Empty);
    }

    [Test]
    public void Gaps_OfAnEventNothingConsumes_NamesItAndTheMissingConsumer()
    {
        // Act
        IReadOnlyList<string> gaps = EventCoverage.Gaps([Schema], [Producer], Map);

        // Assert
        Assert.That(string.Join('\n', gaps), Is.EqualTo("SeatReleased: no consumer in src/ (AddEventConsumer<SeatReleased>)"));
    }

    // A record of the same name that is not the integration event, such as a domain event, is no producer
    [TestCase("")]
    [TestCase("raised.Add(new SeatReleased(id));")]
    public void Gaps_OfAnEventNothingPublishes_NamesItAndTheMissingProducer(string notAProducer)
    {
        // Act
        IReadOnlyList<string> gaps = EventCoverage.Gaps([Schema], [notAProducer, Consumer], Map);

        // Assert
        Assert.That(string.Join('\n', gaps), Is.EqualTo("SeatReleased: no producer in src/ (a file that creates the integration event and calls PublishAsync)"));
    }

    // A mention outside section 5 is not a row
    [TestCase("## 5. Events\n\n## 6. Decisions\n| `SeatReleased` | Booking |\n")]
    [TestCase("## 5. Events\n`SeatReleased` stays inside Booking.\n")]
    public void Gaps_OfAnEventWithoutARow_NamesItAndTheMissingRow(string map)
    {
        // Act
        IReadOnlyList<string> gaps = EventCoverage.Gaps([Schema], [Producer, Consumer], map);

        // Assert
        Assert.That(string.Join('\n', gaps), Is.EqualTo("SeatReleased: no row in docs/domain/CONTEXT-MAP.md section 5"));
    }

    [Test]
    public void Gaps_OfTheEventsInThisRepository_AreNone()
    {
        // Arrange
        string root = RepoRoot();
        string[] schemas = [.. Directory.GetFiles(Path.Combine(root, "contracts", "events"), "*.schema.json").Select(path => Path.GetFileName(path))];
        string[] sources = [.. Directory.GetFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories).Select(File.ReadAllText)];
        string contextMap = File.ReadAllText(Path.Combine(root, "docs", "domain", "CONTEXT-MAP.md"));

        // Act
        IReadOnlyList<string> gaps = EventCoverage.Gaps(schemas, sources, contextMap);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(schemas, Is.Not.Empty);
            Assert.That(gaps, Is.Empty, string.Join('\n', gaps));
        });
    }

    private static string RepoRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "FitLife.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("No FitLife.slnx above " + AppContext.BaseDirectory);
    }
}
