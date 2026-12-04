using BookingService.Domain;

namespace BookingService.Application;

/// <summary>
/// Handles <see cref="CancelClassSessionCommand"/> (#239): lets <see cref="ClassSession.Cancel"/> empty the reservations and the
/// waitlist, and saves once; then publishes ClassSessionCancelled (#242). A class session that is already cancelled or has started
/// (#538) is not saved. A refused save throws <see cref="ConcurrencyConflictException"/>, which the API answers with 409
/// <c>ConcurrentChange</c> (#245).
/// </summary>
public sealed class CancelClassSessionCommandHandler
{
    private readonly IClassSessionRepository _classSessions;
    private readonly TimeProvider _clock;

    /// <summary>Creates the handler.</summary>
    /// <param name="classSessions">Where class sessions are stored.</param>
    /// <param name="clock">Tells the time now.</param>
    public CancelClassSessionCommandHandler(IClassSessionRepository classSessions, TimeProvider clock)
    {
        _classSessions = classSessions;
        _clock = clock;
    }

    /// <summary>Cancels the class session.</summary>
    /// <param name="command">The class session.</param>
    /// <param name="cancellationToken">Stops the calls.</param>
    /// <returns>Whether it was cancelled, or why nothing was saved.</returns>
    public async Task<CancelClassSessionOutcome> Handle(CancelClassSessionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ClassSession? classSession = await _classSessions.GetByIdAsync(command.ClassSessionId, cancellationToken).ConfigureAwait(false);
        if (classSession is null)
        {
            return CancelClassSessionOutcome.ClassSessionNotFound;
        }

        if (!classSession.MayBeChangedBy(command.By))
        {
            return CancelClassSessionOutcome.NotYourClassSession;
        }

        switch (classSession.Cancel(_clock))
        {
            case CancelResult.AlreadyCancelled:
                return CancelClassSessionOutcome.ClassSessionAlreadyCancelled;
            case CancelResult.ClassSessionStarted:
                return CancelClassSessionOutcome.ClassSessionStarted;
            default:
                break;
        }

        await _classSessions.SaveAsync(classSession, BookingEvents.ClassSessionCancelled(classSession), cancellationToken).ConfigureAwait(false); // with its event (#242, #980)
        return CancelClassSessionOutcome.Cancelled;
    }
}
