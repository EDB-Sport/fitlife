using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using NLog;
using NLog.Config;
using NLog.Layouts;
using NLog.Loki;
using NUnit.Framework;

namespace FitLife.Logging.Testing;

/// <summary>
/// The shared nlog.config (libs/nlog.config) sends structured logs to Loki with the labels the Grafana dashboard expects.
/// A service's <c>LoggingConfigurationTests</c> derives from this base and supplies the log event that differs (#1071).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "#1071: the services keep the test names they had before the base class, and test names are sentences (tests/README.md).")]
public abstract class LoggingConfigurationTestsBase
{
    private static readonly string[] LokiLabels = ["app", "server", "version"];

    /// <summary>The logger name of the log event the layout renders, e.g. <c>Booking</c>.</summary>
    protected abstract string LoggerName { get; }

    /// <summary>The message of the log event, e.g. <c>Reservation made</c>.</summary>
    protected abstract string Message { get; }

    /// <summary>The name of the event property the JSON line must carry, e.g. <c>ReservationId</c>.</summary>
    protected abstract string PropertyName { get; }

    /// <summary>The value of that event property, e.g. <c>r-1</c>.</summary>
    protected abstract string PropertyValue { get; }

    /// <summary>The config makes NLog throw on its own errors, so a broken nlog.config fails at start-up.</summary>
    [Test]
    public void Load_ThrowsOnConfigErrors()
    {
        // Arrange & Act
        XmlLoggingConfiguration configuration = Load();

        // Assert
        Assert.That(configuration.LogFactory.ThrowConfigExceptions, Is.True);
    }

    /// <summary>The Loki target has exactly the labels app, server and version.</summary>
    [Test]
    public void LokiTarget_HasOnlyTheLabelsAppServerAndVersion()
    {
        // Arrange
        XmlLoggingConfiguration configuration = Load();

        // Act
        IEnumerable<string> labels = LokiTarget(configuration).Labels.Select(label => label.Name);

        // Assert
        Assert.That(labels, Is.EquivalentTo(LokiLabels));
    }

    /// <summary>The Loki target writes one JSON line with the level, message, correlation ID and event properties.</summary>
    [Test]
    public void LokiTarget_WritesJsonWithLevelMessageCorrelationIdAndEventProperties()
    {
        // Arrange
        Layout layout = LokiTarget(Load()).Layout;
        var logEvent = new LogEventInfo(LogLevel.Error, LoggerName, Message);
        logEvent.Properties[PropertyName] = PropertyValue;

        // Act
        string line;
        using (ScopeContext.PushProperty("CorrelationId", "c-1"))
        {
            line = layout.Render(logEvent);
        }

        // Assert
        using var json = JsonDocument.Parse(line);
        JsonElement fields = json.RootElement;
        Assert.That(fields.GetProperty("level").GetString(), Is.EqualTo("Error"));
        Assert.That(fields.GetProperty("message").GetString(), Is.EqualTo(Message));
        Assert.That(fields.GetProperty("CorrelationId").GetString(), Is.EqualTo("c-1"));
        Assert.That(fields.GetProperty(PropertyName).GetString(), Is.EqualTo(PropertyValue));
    }

    private static XmlLoggingConfiguration Load()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "nlog.config");
        return new XmlLoggingConfiguration(path);
    }

    private static LokiTarget LokiTarget(LoggingConfiguration configuration)
    {
        return configuration.AllTargets.OfType<LokiTarget>().Single();
    }
}
