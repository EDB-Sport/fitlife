using System.Text.RegularExpressions;

namespace FitLife.Contracts.Testing;

/// <summary>
/// Whether every event in <c>contracts/events/</c> is published, consumed and in the context map (#701). It reads the
/// source text, so it needs no reference to a service.
/// </summary>
public static class EventCoverage
{
    private const string SchemaSuffix = ".schema.json";
    private const string EventsNamespace = "FitLife.Messaging.Events";
    private const string SectionHeading = "## 5.";

    private static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds(5);

    /// <summary>What is missing for each event.</summary>
    /// <param name="schemaFileNames">The file names in <c>contracts/events/</c> that end in <c>.schema.json</c>.</param>
    /// <param name="sources">The text of every C# file under <c>src/</c>.</param>
    /// <param name="contextMap">The text of <c>docs/domain/CONTEXT-MAP.md</c>.</param>
    /// <returns>One line per missing producer, consumer or row, naming the event; empty when nothing is missing.</returns>
    public static IReadOnlyList<string> Gaps(IReadOnlyCollection<string> schemaFileNames, IReadOnlyCollection<string> sources, string contextMap)
    {
        ArgumentNullException.ThrowIfNull(schemaFileNames);
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(contextMap);

        string section = SectionFive(contextMap);
        List<string> gaps = [];
        foreach (string name in schemaFileNames.Select(EventName).Order(StringComparer.Ordinal))
        {
            if (!sources.Any(source => Publishes(source, name)))
            {
                gaps.Add($"{name}: no producer in src/ (a file that creates the integration event and calls PublishAsync)");
            }

            if (!sources.Any(source => source.Contains($"AddEventConsumer<{name}>", StringComparison.Ordinal)))
            {
                gaps.Add($"{name}: no consumer in src/ (AddEventConsumer<{name}>)");
            }

            if (!section.Contains($"\n| `{name}` |", StringComparison.Ordinal))
            {
                gaps.Add($"{name}: no row in docs/domain/CONTEXT-MAP.md section 5");
            }
        }

        return gaps;
    }

    /// <summary><c>reservation-made.schema.json</c> is the event <c>ReservationMade</c>.</summary>
    private static string EventName(string schemaFileName)
    {
        string[] words = schemaFileName.Replace(SchemaSuffix, string.Empty, StringComparison.Ordinal).Split('-');
        return string.Concat(words.Select(word => char.ToUpperInvariant(word[0]) + word[1..]));
    }

    // The file calls PublishAsync and creates the integration event: under its own name with the events' namespace
    // imported, or under a using alias. A domain event of the same name imports neither.
    private static bool Publishes(string source, string name)
    {
        if (!source.Contains("PublishAsync", StringComparison.Ordinal))
        {
            return false;
        }

        if (source.Contains($"using {EventsNamespace};", StringComparison.Ordinal) && Creates(source, name))
        {
            return true;
        }

        Match alias = Regex.Match(source, $@"using (\w+) = {Regex.Escape(EventsNamespace)}\.{name};", RegexOptions.None, MatchTimeout);
        return alias.Success && Creates(source, alias.Groups[1].Value);
    }

    private static bool Creates(string source, string typeName)
    {
        return source.Contains($"new {typeName}(", StringComparison.Ordinal);
    }

    // From the heading of section 5 to the next heading of that level
    private static string SectionFive(string contextMap)
    {
        string text = contextMap.ReplaceLineEndings("\n");
        int start = text.IndexOf(SectionHeading, StringComparison.Ordinal);
        if (start < 0)
        {
            return string.Empty;
        }

        int end = text.IndexOf("\n## ", start + SectionHeading.Length, StringComparison.Ordinal);
        if (end < 0)
        {
            return text[start..];
        }

        return text[start..end];
    }
}
