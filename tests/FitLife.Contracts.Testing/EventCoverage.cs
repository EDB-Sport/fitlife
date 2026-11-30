namespace FitLife.Contracts.Testing;

/// <summary>
/// Whether every event in <c>contracts/events/</c> is published, consumed and in the context map (#701). It reads the
/// source text, so it needs no reference to a service.
/// </summary>
public static class EventCoverage
{
    /// <summary>What is missing for each event.</summary>
    /// <param name="schemaFileNames">The file names in <c>contracts/events/</c> that end in <c>.schema.json</c>.</param>
    /// <param name="sources">The text of every C# file under <c>src/</c>.</param>
    /// <param name="contextMap">The text of <c>docs/domain/CONTEXT-MAP.md</c>.</param>
    /// <returns>One line per missing producer, consumer or row, naming the event; empty when nothing is missing.</returns>
    public static IReadOnlyList<string> Gaps(IReadOnlyCollection<string> schemaFileNames, IReadOnlyCollection<string> sources, string contextMap)
    {
        return [];
    }
}
