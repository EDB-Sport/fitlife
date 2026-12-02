using FitLife.Logging.Testing;

namespace BookingService.Tests;

/// <summary>BookingService logs through the shared nlog.config (libs/nlog.config); the cases are in the base (#1071).</summary>
public sealed class LoggingConfigurationTests : LoggingConfigurationTestsBase
{
    /// <inheritdoc />
    protected override string LoggerName => "Booking";

    /// <inheritdoc />
    protected override string Message => "Reservation made";

    /// <inheritdoc />
    protected override string PropertyName => "ReservationId";

    /// <inheritdoc />
    protected override string PropertyValue => "r-1";
}
