using FitLife.Logging.Testing;

namespace TrainingService.Tests;

/// <summary>TrainingService logs through the shared nlog.config (libs/nlog.config); the cases are in the base (#1071).</summary>
public sealed class LoggingConfigurationTests : LoggingConfigurationTestsBase
{
    /// <inheritdoc />
    protected override string LoggerName => "Training";

    /// <inheritdoc />
    protected override string Message => "Reservation made";

    /// <inheritdoc />
    protected override string PropertyName => "ReservationId";

    /// <inheritdoc />
    protected override string PropertyValue => "r-1";
}
