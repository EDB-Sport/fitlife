using FitLife.Logging.Testing;

namespace IdentityService.Tests;

/// <summary>IdentityService logs through the shared nlog.config (libs/nlog.config); the cases are in the base (#1071).</summary>
public sealed class LoggingConfigurationTests : LoggingConfigurationTestsBase
{
    /// <inheritdoc />
    protected override string LoggerName => "Identity";

    /// <inheritdoc />
    protected override string Message => "Account created";

    /// <inheritdoc />
    protected override string PropertyName => "AccountId";

    /// <inheritdoc />
    protected override string PropertyValue => "a-1";
}
