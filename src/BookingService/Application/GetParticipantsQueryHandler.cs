using BookingService.Domain;

namespace BookingService.Application;

/// <summary>Answers <see cref="GetParticipantsQuery"/> (#1024). A read: nothing changes and no other service is called.</summary>
public sealed class GetParticipantsQueryHandler
{
    private readonly IClassSessionRepository _classSessions;

    /// <summary>Creates the handler.</summary>
    /// <param name="classSessions">Where class sessions are stored.</param>
    public GetParticipantsQueryHandler(IClassSessionRepository classSessions)
    {
        _classSessions = classSessions;
    }

    /// <summary>The members on the class session.</summary>
    /// <param name="query">The class session.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The members, or null when there is no such class session.</returns>
    public async Task<Participants?> Handle(GetParticipantsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ClassSession? classSession = await _classSessions.GetByIdAsync(query.ClassSessionId, cancellationToken).ConfigureAwait(false);
        if (classSession is null)
        {
            return null;
        }

        return new Participants(
            [.. classSession.Reservations.Select(reservation => reservation.MemberId)],
            [.. classSession.Waitlist.Select((waitlistEntry, index) => new WaitlistPosition(waitlistEntry.MemberId, index + 1))]);
    }
}
