using FitLife.Messaging;
using FitLife.Messaging.Events;

namespace BookingService.Application;

/// <summary>
/// Medlemskab opsagt (#244, #913): the member keeps the right to book until the membership ends after the last training day,
/// so nothing is freed now. Booking keeps the member's last training day as a <see cref="CancelledMembership"/>, and
/// <see cref="EndCancelledMembershipsHandler"/> frees the seats after that day once it has passed. Idempotent on the member: a
/// redelivery stores the same day again. It keeps when the member cancelled, so a withdrawal handled first still wins (#1290).
/// </summary>
/// <param name="cancelledMemberships">Where Booking keeps the cancelled memberships.</param>
/// <param name="logger">Logs an event whose member id isn't one of Membership's.</param>
public sealed partial class MembershipCancelledSubscriber(ICancelledMembershipRepository cancelledMemberships, ILogger<MembershipCancelledSubscriber> logger)
    : IEventSubscriber<MembershipCancelled>
{
    /// <inheritdoc />
    public Task HandleAsync(MembershipCancelled integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        if (!Guid.TryParse(integrationEvent.MemberId, out Guid memberId))
        {
            // Booking's reservations hold Membership's member ids, which are Guids: no seat can be this member's
            LogUnknownMemberId(integrationEvent.MemberId);
            return Task.CompletedTask;
        }

        return cancelledMemberships.SaveAsync(new CancelledMembership(memberId, integrationEvent.LastTrainingDay, integrationEvent.CancelledAt), cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "MembershipCancelled for member id {MemberId}, which is not a Guid: nothing to keep")]
    private partial void LogUnknownMemberId(string memberId);
}
