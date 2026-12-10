using Microsoft.Extensions.Logging;

namespace FitLife.Correlation.Tests;

/// <summary>A logger that records each line with its named fields, which NLog writes as JSON properties.</summary>
internal sealed class RecordingLogger<T> : ILogger<T>
{
    public List<Line> Lines { get; } = [];

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull
    {
        return null;
    }

    public bool IsEnabled(LogLevel logLevel)
    {
        return true;
    }

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        IEnumerable<KeyValuePair<string, object?>> pairs = state as IEnumerable<KeyValuePair<string, object?>> ?? [];
        var fields = pairs.ToDictionary(StringComparer.Ordinal);
        Lines.Add(new Line(logLevel, formatter(state, exception), fields));
    }

    public sealed record Line(LogLevel Level, string Message, IReadOnlyDictionary<string, object?> Fields);
}
