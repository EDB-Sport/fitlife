using BookingService.Domain;

namespace BookingService.Application;

/// <summary>
/// Handles <see cref="ChangeClassSessionCapacityCommand"/> (#1029): lets <see cref="ClassSession.ChangeCapacity"/> change the
/// capacity, and saves once with a <c>ReservationMade</c> for each waitlist entry that got a new seat. A capacity the class
/// session refuses is not saved.
/// </summary>
public sealed class ChangeClassSessionCapacityCommandHandler
{
    private readonly IClassSessionRepository _classSessions;
    private readonly TimeProvider _clock;

    /// <summary>Creates the handler.</summary>
    /// <param name="classSessions">Where class sessions are stored.</param>
    /// <param name="clock">Tells the time now.</param>
    public ChangeClassSessionCapacityCommandHandler(IClassSessionRepository classSessions, TimeProvider clock)
    {
        _classSessions = classSessions;
        _clock = clock;
    }

    /// <summary>Changes the class session's capacity.</summary>
    /// <param name="command">The class session and its new capacity.</param>
    /// <param name="cancellationToken">Stops the calls.</param>
    /// <returns>Whether it was changed, or why nothing was saved.</returns>
    public async Task<ChangeClassSessionCapacityOutcome> Handle(ChangeClassSessionCapacityCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ClassSession? classSession = await _classSessions.GetByIdAsync(command.ClassSessionId, cancellationToken).ConfigureAwait(false);
        if (classSession is null)
        {
            return ChangeClassSessionCapacityOutcome.ClassSessionNotFound;
        }

        if (!classSession.MayBeChangedBy(command.By))
        {
            return ChangeClassSessionCapacityOutcome.NotYourClassSession;
        }

        switch (classSession.ChangeCapacity(command.NewCapacity, _clock))
        {
            case ChangeCapacityResult.ClassSessionCancelled:
                return ChangeClassSessionCapacityOutcome.ClassSessionCancelled;
            case ChangeCapacityResult.ClassSessionStarted:
                return ChangeClassSessionCapacityOutcome.ClassSessionStarted;
            case ChangeCapacityResult.CapacityUnderOne:
                return ChangeClassSessionCapacityOutcome.CapacityUnderOne;
            case ChangeCapacityResult.CapacityOverLimit:
                return ChangeClassSessionCapacityOutcome.CapacityOverLimit;
            case ChangeCapacityResult.CapacityUnderReservations:
                return ChangeClassSessionCapacityOutcome.CapacityUnderReservations;
            case ChangeCapacityResult.PersonalTrainingShape:
                return ChangeClassSessionCapacityOutcome.PersonalTrainingShape;
            default:
                break;
        }

        // With its events (#980). A refused save throws ConcurrencyConflictException: 409 ConcurrentChange (#245)
        await _classSessions.SaveAsync(classSession, BookingEvents.ReservationsMade(classSession), cancellationToken).ConfigureAwait(false);

        return ChangeClassSessionCapacityOutcome.Changed;
    }
}
