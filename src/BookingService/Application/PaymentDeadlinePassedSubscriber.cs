using FitLife.Messaging;
using FitLife.Messaging.Events;

namespace BookingService.Application;

/// <summary>
/// Betalingsfrist overskredet (#864, #754 option 1): frees the member's reservations and waitlist entries on every class
/// session that hasn't started, never as late cancellations. The steps are <see cref="CancelForMembershipSteps"/>, which only
/// read class sessions that start after now. Idempotent on the member and the day payment went missing: a redelivery finds
/// nothing left to cancel.
/// </summary>
/// <param name="classSessions">Where class sessions are stored.</param>
/// <param name="events">Publishes what the class session raised, after the save.</param>
/// <param name="clock">Tells the time now.</param>
/// <param name="logger">Logs an event whose member id isn't one of Membership's.</param>
public sealed partial class PaymentDeadlinePassedSubscriber(
    IClassSessionRepository classSessions, BookingEventPublisher events, TimeProvider clock, ILogger<PaymentDeadlinePassedSubscriber> logger)
    : IEventSubscriber<PaymentDeadlinePassed>
{
    private readonly CancelForMembershipSteps _steps = new(classSessions, events, clock);

    /// <inheritdoc />
    public Task HandleAsync(PaymentDeadlinePassed integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        if (!Guid.TryParse(integrationEvent.MemberId, out Guid memberId))
        {
            // Booking's reservations hold Membership's member ids, which are Guids: no seat can be this member's
            LogUnknownMemberId(integrationEvent.MemberId);
            return Task.CompletedTask;
        }

        return _steps.RunAsync(memberId, static _ => true, cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "PaymentDeadlinePassed for member id {MemberId}, which is not a Guid: nothing to free")]
    private partial void LogUnknownMemberId(string memberId);
}
