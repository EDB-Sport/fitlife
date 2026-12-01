using BookingService.Domain;

namespace BookingService.Application;

/// <summary>
/// Handles <see cref="CancelReservationCommand"/> (#262): asks Membership who the member is, then lets
/// <see cref="ClassSession.CancelReservation"/> decide, and saves once, only when it cancelled (a refused save throws <see cref="ConcurrencyConflictException"/>, #245); then publishes ReservationCancelled (#242), and ReservationMade for a seat the first waitlist entry got (#192). Whether the membership is active
/// doesn't matter: a paused member may still cancel. Who gets the seat and whether it is late are the aggregate's rules.
/// </summary>
public sealed class CancelReservationCommandHandler
{
    private readonly IMembershipClient _membership;
    private readonly IClassSessionRepository _classSessions;
    private readonly BookingEventPublisher _events;
    private readonly TimeProvider _clock;

    /// <summary>Creates the handler.</summary>
    /// <param name="membership">Who the member behind an account is.</param>
    /// <param name="classSessions">Where class sessions are stored.</param>
    /// <param name="events">Publishes ReservationCancelled (#242) and ReservationMade (#192) after the save.</param>
    /// <param name="clock">Tells the time now.</param>
    public CancelReservationCommandHandler(IMembershipClient membership, IClassSessionRepository classSessions, BookingEventPublisher events, TimeProvider clock)
    {
        _membership = membership;
        _classSessions = classSessions;
        _events = events;
        _clock = clock;
    }

    /// <summary>Cancels the reservation of the member behind the account.</summary>
    /// <param name="command">The class session, the account and the member's token.</param>
    /// <param name="cancellationToken">Stops the calls.</param>
    /// <returns>How it went.</returns>
    public async Task<CancelReservationOutcome> Handle(CancelReservationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        MemberLookup member = await _membership.FindMemberAsync(command.AccountId, command.BearerToken, cancellationToken).ConfigureAwait(false);
        if (member.Outcome == MemberLookupOutcome.Unavailable)
        {
            return CancelReservationOutcome.MembershipUnavailable;
        }

        if (member.Outcome != MemberLookupOutcome.Found)
        {
            return CancelReservationOutcome.NoReservation;
        }

        ClassSession? classSession = await _classSessions.GetByIdAsync(command.ClassSessionId, cancellationToken).ConfigureAwait(false);
        if (classSession is null)
        {
            return CancelReservationOutcome.ClassSessionNotFound;
        }

        List<Reservation> reservationsBeforeTheCancel = [.. classSession.Reservations]; // ReservationCancelled needs the id of the seat that goes (#242)
        CancellationResult result = classSession.CancelReservation(member.MemberId, _clock);
        if (result == CancellationResult.ClassSessionStarted)
        {
            return CancelReservationOutcome.ClassSessionStarted;
        }

        if (result == CancellationResult.NoReservation)
        {
            return CancelReservationOutcome.NoReservation;
        }

        // A refused save throws ConcurrencyConflictException: the shared mapping answers 409 ConcurrentChange (#245)
        await _classSessions.SaveAsync(classSession, cancellationToken).ConfigureAwait(false);
        await _events.PublishReservationsCancelledAsync(classSession, reservationsBeforeTheCancel).ConfigureAwait(false);
        await _events.PublishReservationsMadeAsync(classSession).ConfigureAwait(false); // the seat the first waitlist entry got (#192)
        return CancelReservationOutcome.Cancelled;
    }
}
