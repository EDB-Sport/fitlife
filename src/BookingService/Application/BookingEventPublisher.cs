using BookingService.Domain;
using FitLife.Messaging;
using ClassSessionCancelledEvent = FitLife.Messaging.Events.ClassSessionCancelled;
using ClassSessionChangedEvent = FitLife.Messaging.Events.ClassSessionChanged;
using ReservationCancelledEvent = FitLife.Messaging.Events.ReservationCancelled;
using ReservationMadeEvent = FitLife.Messaging.Events.ReservationMade;

namespace BookingService.Application;

/// <summary>
/// Publishes Booking's integration events after the change is saved (#192, #242). A failed publish is logged and the change is
/// kept, so the caller's answer is the same (#192's safe default; no outbox, so the event is lost).
/// </summary>
/// <param name="events">The RabbitMQ publisher.</param>
/// <param name="logger">Logs a publish that failed.</param>
public sealed partial class BookingEventPublisher(IEventPublisher events, ILogger<BookingEventPublisher> logger)
{
    /// <summary>Publishes <c>ReservationMade</c> for the member's reservation on the class session.</summary>
    /// <param name="classSession">The saved class session.</param>
    /// <param name="memberId">The member who got the seat.</param>
    /// <returns>A task that completes when the event is published or the failure is logged.</returns>
    public Task PublishReservationMadeAsync(ClassSession classSession, Guid memberId)
    {
        ArgumentNullException.ThrowIfNull(classSession);
        Reservation reservation = classSession.Reservations.Single(seat => seat.MemberId == memberId);
        return PublishAsync(new ReservationMadeEvent(reservation.Id.ToString(), classSession.Id.ToString(), memberId.ToString(), classSession.StartTime));
    }

    /// <summary>Publishes <c>ReservationMade</c> for every seat the class session's domain events say a waitlist entry got.</summary>
    /// <param name="classSession">The saved class session.</param>
    /// <returns>A task that completes when the events are published or the failures are logged.</returns>
    public async Task PublishReservationsMadeAsync(ClassSession classSession)
    {
        ArgumentNullException.ThrowIfNull(classSession);
        foreach (ReservationMade reservationMade in classSession.DomainEvents.OfType<ReservationMade>())
        {
            await PublishReservationMadeAsync(classSession, reservationMade.MemberId).ConfigureAwait(false);
        }
    }

    /// <summary>Publishes <c>ReservationCancelled</c> for every seat the class session's domain events say a member gave up.</summary>
    /// <param name="classSession">The saved class session.</param>
    /// <param name="reservationsBeforeTheCancel">
    /// The reservations as they were before the cancel: the cancelled one is gone from the class session, and the domain event
    /// doesn't carry its id.
    /// </param>
    /// <returns>A task that completes when the events are published or the failures are logged.</returns>
    public async Task PublishReservationsCancelledAsync(ClassSession classSession, IReadOnlyList<Reservation> reservationsBeforeTheCancel)
    {
        ArgumentNullException.ThrowIfNull(classSession);
        ArgumentNullException.ThrowIfNull(reservationsBeforeTheCancel);
        foreach (ReservationCancelled cancelled in classSession.DomainEvents.OfType<ReservationCancelled>())
        {
            Reservation reservation = reservationsBeforeTheCancel.Single(seat => seat.MemberId == cancelled.MemberId);
            await PublishAsync(new ReservationCancelledEvent(
                reservation.Id.ToString(), classSession.Id.ToString(), cancelled.MemberId.ToString(), classSession.StartTime, cancelled.IsLateCancellation)).ConfigureAwait(false);
        }
    }

    /// <summary>Publishes <c>ClassSessionCancelled</c> when the class session's domain events say it was cancelled.</summary>
    /// <param name="classSession">The saved class session.</param>
    /// <returns>A task that completes when the event is published or the failure is logged.</returns>
    public async Task PublishClassSessionCancelledAsync(ClassSession classSession)
    {
        ArgumentNullException.ThrowIfNull(classSession);
        foreach (ClassSessionCancelled cancelled in classSession.DomainEvents.OfType<ClassSessionCancelled>())
        {
            await PublishAsync(new ClassSessionCancelledEvent(classSession.Id.ToString(), AsText(cancelled.MemberIds), classSession.StartTime)).ConfigureAwait(false);
        }
    }

    /// <summary>Publishes <c>ClassSessionChanged</c> for every new start the class session's domain events tell of.</summary>
    /// <param name="classSession">The saved class session.</param>
    /// <returns>A task that completes when the events are published or the failures are logged.</returns>
    public async Task PublishClassSessionChangedAsync(ClassSession classSession)
    {
        ArgumentNullException.ThrowIfNull(classSession);
        foreach (ClassSessionChanged changed in classSession.DomainEvents.OfType<ClassSessionChanged>())
        {
            await PublishAsync(new ClassSessionChangedEvent(classSession.Id.ToString(), AsText(changed.MemberIds), changed.PreviousStartTime, changed.StartTime)).ConfigureAwait(false);
        }
    }

    private static List<string> AsText(IReadOnlyList<Guid> memberIds)
    {
        return [.. memberIds.Select(memberId => memberId.ToString())];
    }

    private async Task PublishAsync<TEvent>(TEvent integrationEvent)
        where TEvent : IIntegrationEvent
    {
        try
        {
            // Not the request's token: the change is saved, so a caller that goes away doesn't stop its event either
            await events.PublishAsync(integrationEvent, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException) // none of RabbitMQ's errors may undo the saved change
        {
            LogPublishFailed(TEvent.RoutingKey, exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The change is saved, but {RoutingKey} wasn't published")]
    private partial void LogPublishFailed(string routingKey, Exception exception);
}
