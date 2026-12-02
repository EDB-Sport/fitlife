using FitLife.Logging.Testing;

namespace MembershipService.Tests;

/// <summary>MembershipService logs through the shared nlog.config (libs/nlog.config); the cases are in the base (#1071).</summary>
public sealed class LoggingConfigurationTests : LoggingConfigurationTestsBase
{
    /// <inheritdoc />
    protected override string LoggerName => "Membership";

    /// <inheritdoc />
    protected override string Message => "Member joined";

    /// <inheritdoc />
    protected override string PropertyName => "MemberId";

    /// <inheritdoc />
    protected override string PropertyValue => "m-1";
}
