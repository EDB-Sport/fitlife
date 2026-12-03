using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace FitLife.Messaging.Events;

/// <summary>
/// Betalingsfrist overskredet: a membership has been Betaling mangler for 7 days. Published by Membership, consumed by Booking and Notification. Schema: <c>contracts/events/payment-deadline-passed.schema.json</c>, generated from this record (#491, #863).
/// </summary>
/// <param name="MemberId">The member whose fee is still missing (MemberId).</param>
/// <param name="PaymentMissingSince">The day the membership became Betaling mangler, a date without a time.</param>
/// <param name="PassedAt">When Membership found the deadline passed, ISO 8601 with an offset.</param>
[Description("Betalingsfrist overskredet: a membership has been Betaling mangler for 7 days. Published once per missing payment by Membership, consumed by Booking and Notification: Booking frees the member's future seats, and Notification tells the member (docs/domain/CONTEXT-MAP.md section 5). The membership itself is kept. The message carries the correlation ID in its X-Correlation-ID header, not in the body.")]
public sealed record PaymentDeadlinePassed(
    [property: Description("The member whose fee is still missing (MemberId). Consumers use it with paymentMissingSince to handle the same event only once."), MinLength(1)] string MemberId,
    [property: Description("The day the membership became Betaling mangler, a date without a time.")] DateOnly PaymentMissingSince,
    [property: Description("When Membership found the deadline passed, ISO 8601 with an offset.")] DateTimeOffset PassedAt) : IIntegrationEvent
{
    /// <inheritdoc />
    public static string RoutingKey => "payment-deadline-passed";

    /// <inheritdoc />
    public static IIntegrationEvent Example => new PaymentDeadlinePassed(
        "7d0f6c1a-2b3c-4d5e-8f90-a1b2c3d4e5f6",
        new DateOnly(2026, 12, 1),
        new DateTimeOffset(2026, 12, 8, 0, 30, 0, TimeSpan.Zero));
}
