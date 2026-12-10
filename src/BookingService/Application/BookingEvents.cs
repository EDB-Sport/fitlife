using System.Text;
using BookingService.Domain;
using FitLife.Messaging;
using ClassSessionCancelledEvent = FitLife.Messaging.Events.ClassSessionCancelled;
using ClassSessionChangedEvent = FitLife.Messaging.Events.ClassSessionChanged;
using ReservationCancelledEvent = FitLife.Messaging.Events.ReservationCancelled;
using ReservationMadeEvent = FitLife.Messaging.Events.ReservationMade;

namespace BookingService.Application;

/// <summary>
/// Booking's four integration events (#192, #242) as the pending events a handler saves with the class session (#980), and
/// back. The handler saves them in the same write as the change; <c>Jobs/PendingEventsJob</c> publishes them.
/// </summary>
public static class BookingEvents
{
    private static readonly Dictionary<string, Func<PendingEvent, object>> Readers = new(StringComparer.Ordinal)
    {
        [ReservationMadeEvent.RoutingKey] = ReadAs<ReservationMadeEvent>,
        [ReservationCancelledEvent.RoutingKey] = ReadAs<ReservationCancelledEvent>,
        [ClassSessionCancelledEvent.RoutingKey] = ReadAs<ClassSessionCancelledEvent>,
        [ClassSessionChangedEvent.RoutingKey] = ReadAs<ClassSessionChangedEvent>,
    };

    private static readonly Dictionary<string, Func<IEventPublisher, PendingEvent, CancellationToken, Task>> Publishers = new(StringComparer.Ordinal)
    {
        [ReservationMadeEvent.RoutingKey] = PublishAs<ReservationMadeEvent>,
        [ReservationCancelledEvent.RoutingKey] = PublishAs<ReservationCancelledEvent>,
        [ClassSessionCancelledEvent.RoutingKey] = PublishAs<ClassSessionCancelledEvent>,
        [ClassSessionChangedEvent.RoutingKey] = PublishAs<ClassSessionChangedEvent>,
    };

    /// <summary><c>ReservationMade</c> for the member's reservation on the class session.</summary>
    /// <param name="classSession">The changed class session.</param>
    /// <param name="memberId">The member who got the seat.</param>
    /// <returns>The one pending event.</returns>
    public static PendingEvent ReservationMade(ClassSession classSession, Guid memberId)
    {
        ArgumentNullException.ThrowIfNull(classSession);
        Reservation reservation = classSession.Reservations.Single(seat => seat.MemberId == memberId);
        return PendingEvent.For(new ReservationMadeEvent(
            reservation.Id.ToString(), classSession.Id.ToString(), memberId.ToString(), classSession.StartTime, reservation.IsFromWaitlist));
    }

    /// <summary><c>ReservationMade</c> for every seat the class session's domain events say a waitlist entry got.</summary>
    /// <param name="classSession">The changed class session.</param>
    /// <returns>The pending events, possibly none.</returns>
    public static IReadOnlyList<PendingEvent> ReservationsMade(ClassSession classSession)
    {
        ArgumentNullException.ThrowIfNull(classSession);
        return [.. classSession.DomainEvents.OfType<ReservationMade>().Select(reservationMade => ReservationMade(classSession, reservationMade.MemberId))];
    }

    /// <summary><c>ReservationCancelled</c> for every seat the class session's domain events say a member gave up.</summary>
    /// <param name="classSession">The changed class session.</param>
    /// <param name="reservationsBeforeTheCancel">
    /// The reservations as they were before the cancel: the cancelled one is gone from the class session, and the domain event
    /// doesn't carry its id.
    /// </param>
    /// <returns>The pending events, possibly none.</returns>
    public static IReadOnlyList<PendingEvent> ReservationsCancelled(ClassSession classSession, IReadOnlyList<Reservation> reservationsBeforeTheCancel)
    {
        ArgumentNullException.ThrowIfNull(classSession);
        ArgumentNullException.ThrowIfNull(reservationsBeforeTheCancel);
        return [.. classSession.DomainEvents.OfType<ReservationCancelled>().Select(cancelled =>
        {
            Reservation reservation = reservationsBeforeTheCancel.Single(seat => seat.MemberId == cancelled.MemberId);
            return PendingEvent.For(new ReservationCancelledEvent(
                reservation.Id.ToString(), classSession.Id.ToString(), cancelled.MemberId.ToString(), classSession.StartTime, cancelled.IsLateCancellation));
        })];
    }

    /// <summary><c>ClassSessionCancelled</c> when the class session's domain events say it was cancelled.</summary>
    /// <param name="classSession">The changed class session.</param>
    /// <returns>The pending events, possibly none.</returns>
    public static IReadOnlyList<PendingEvent> ClassSessionCancelled(ClassSession classSession)
    {
        ArgumentNullException.ThrowIfNull(classSession);
        return [.. classSession.DomainEvents.OfType<ClassSessionCancelled>().Select(cancelled =>
            PendingEvent.For(new ClassSessionCancelledEvent(classSession.Id.ToString(), AsText(cancelled.MemberIds), classSession.StartTime)))];
    }

    /// <summary><c>ClassSessionChanged</c> for every new start the class session's domain events tell of.</summary>
    /// <param name="classSession">The changed class session.</param>
    /// <returns>The pending events, possibly none.</returns>
    public static IReadOnlyList<PendingEvent> ClassSessionChanged(ClassSession classSession)
    {
        ArgumentNullException.ThrowIfNull(classSession);
        return [.. classSession.DomainEvents.OfType<ClassSessionChanged>().Select(changed =>
            PendingEvent.For(new ClassSessionChangedEvent(classSession.Id.ToString(), AsText(changed.MemberIds), changed.PreviousStartTime, changed.StartTime, AsText(changed.WaitlistedMemberIds))))];
    }

    /// <summary>The integration event a pending event holds.</summary>
    /// <param name="pendingEvent">The pending event.</param>
    /// <returns>The event, as the record of its routing key.</returns>
    /// <exception cref="InvalidOperationException">The routing key is none of Booking's four events.</exception>
    public static object Read(PendingEvent pendingEvent)
    {
        ArgumentNullException.ThrowIfNull(pendingEvent);
        return ReaderOf(Readers, pendingEvent)(pendingEvent);
    }

    /// <summary>Publishes a pending event with its id as the message id. The caller sets the correlation ID it was saved with.</summary>
    /// <param name="events">The RabbitMQ publisher.</param>
    /// <param name="pendingEvent">The pending event.</param>
    /// <param name="cancellationToken">Cancels the publish.</param>
    /// <returns>A task that completes when RabbitMQ has taken the message.</returns>
    /// <exception cref="InvalidOperationException">The routing key is none of Booking's four events.</exception>
    public static Task PublishAsync(IEventPublisher events, PendingEvent pendingEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(pendingEvent);
        return ReaderOf(Publishers, pendingEvent)(events, pendingEvent, cancellationToken);
    }

    private static TValue ReaderOf<TValue>(Dictionary<string, TValue> byRoutingKey, PendingEvent pendingEvent)
    {
        if (byRoutingKey.TryGetValue(pendingEvent.RoutingKey, out TValue? value))
        {
            return value;
        }

        throw new InvalidOperationException($"Pending event {pendingEvent.Id} has routing key {pendingEvent.RoutingKey}, which is none of Booking's events.");
    }

    private static TEvent Deserialize<TEvent>(PendingEvent pendingEvent)
        where TEvent : IIntegrationEvent
    {
        return EventJson.Deserialize<TEvent>(Encoding.UTF8.GetBytes(pendingEvent.Body));
    }

    private static object ReadAs<TEvent>(PendingEvent pendingEvent)
        where TEvent : IIntegrationEvent
    {
        return Deserialize<TEvent>(pendingEvent);
    }

    private static Task PublishAs<TEvent>(IEventPublisher events, PendingEvent pendingEvent, CancellationToken cancellationToken)
        where TEvent : IIntegrationEvent
    {
        return events.PublishAsync(Deserialize<TEvent>(pendingEvent), pendingEvent.Id, cancellationToken);
    }

    private static List<string> AsText(IReadOnlyList<Guid> memberIds)
    {
        return [.. memberIds.Select(memberId => memberId.ToString())];
    }
}
