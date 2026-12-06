using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace FitLife.Messaging.Events;

/// <summary>
/// Opsigelse trukket tilbage: a member took back the cancellation of the membership before the last training day had passed
/// (#1289). Published by Membership, consumed by Booking (#1290) and Notification, which tells the member (#1291). Schema:
/// <c>contracts/events/membership-cancellation-withdrawn.schema.json</c>, generated from this record (#491).
/// </summary>
/// <param name="MemberId">The member whose cancellation is taken back (MemberId); consumers handle the same event once on it and <paramref name="WithdrawnAt"/>.</param>
/// <param name="LastTrainingDay">The last training day of the cancellation that was taken back, a date without a time.</param>
/// <param name="WithdrawnAt">When the member took the cancellation back.</param>
[Description("Opsigelse trukket tilbage: a member took back the cancellation of the membership up to and including the last training day, so the membership doesn't end. Published by Membership, consumed by Booking and Notification: Booking forgets the cancellation and keeps the member's seats after that day, and Notification tells the member the membership continues (#1291; docs/domain/CONTEXT-MAP.md section 5). The message carries the correlation ID in its X-Correlation-ID header, not in the body.")]
public sealed record MembershipCancellationWithdrawn(
    [property: Description("The member whose cancellation is taken back (MemberId). A member can cancel and take it back more than once in a month, with the same last training day, so consumers use it with withdrawnAt to handle the same event only once."), MinLength(1)] string MemberId,
    [property: Description("The last training day of the cancellation that was taken back, a date without a time. It no longer applies.")] DateOnly LastTrainingDay,
    [property: Description("When the member took the cancellation back, with an offset.")] DateTimeOffset WithdrawnAt) : IIntegrationEvent
{
    /// <inheritdoc />
    public static string RoutingKey => "membership-cancellation-withdrawn";

    /// <inheritdoc />
    public static IIntegrationEvent Example => new MembershipCancellationWithdrawn(
        "6741f0c2a9e1b3d4c5f6071a",
        new DateOnly(2027, 1, 31),
        new DateTimeOffset(2027, 1, 12, 9, 30, 0, TimeSpan.Zero));
}
