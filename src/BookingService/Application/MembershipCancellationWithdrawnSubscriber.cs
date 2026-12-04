using FitLife.Messaging;
using FitLife.Messaging.Events;

namespace BookingService.Application;

/// <summary>
/// Opsigelse trukket tilbage (#1290): the member took back the cancellation, so the membership doesn't end. Booking forgets the
/// member's <see cref="CancelledMembership"/> from before <c>withdrawnAt</c> and remembers that moment, so a cancellation from
/// before it that arrives later isn't kept either; <see cref="EndCancelledMembershipsHandler"/> frees nothing after the old last
/// training day. Idempotent: a redelivery forgets nothing more, and keeps a cancellation made after it.
/// </summary>
/// <param name="cancelledMemberships">Where Booking keeps the cancelled memberships.</param>
/// <param name="logger">Logs an event whose member id isn't one of Membership's.</param>
public sealed partial class MembershipCancellationWithdrawnSubscriber(
    ICancelledMembershipRepository cancelledMemberships, ILogger<MembershipCancellationWithdrawnSubscriber> logger)
    : IEventSubscriber<MembershipCancellationWithdrawn>
{
    /// <inheritdoc />
    public Task HandleAsync(MembershipCancellationWithdrawn integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        if (!Guid.TryParse(integrationEvent.MemberId, out Guid memberId))
        {
            // Booking keeps cancelled memberships by Membership's member ids, which are Guids: none can be this member's
            LogUnknownMemberId(integrationEvent.MemberId);
            return Task.CompletedTask;
        }

        return cancelledMemberships.WithdrawAsync(memberId, integrationEvent.WithdrawnAt, cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "MembershipCancellationWithdrawn for member id {MemberId}, which is not a Guid: nothing to forget")]
    private partial void LogUnknownMemberId(string memberId);
}
