using BookingService.Domain;

namespace BookingService.Application;

/// <summary>
/// Answers <see cref="GetMyReservationsQuery"/> (#265): asks Membership who the member behind the account is, then reads the
/// class sessions that start after now where the member has a reservation or a waitlist entry, with the names of their centre
/// and class type. Whether the membership is active doesn't matter. A read: nothing changes and no rule is involved.
/// </summary>
public sealed class GetMyReservationsQueryHandler
{
    private readonly IMembershipClient _membership;
    private readonly IClassSessionRepository _classSessions;
    private readonly IReferenceDataRepository _referenceData;
    private readonly TimeProvider _clock;

    /// <summary>Creates the handler.</summary>
    /// <param name="membership">Who the member behind an account is.</param>
    /// <param name="classSessions">Where class sessions are stored.</param>
    /// <param name="referenceData">The centres and class types.</param>
    /// <param name="clock">Tells the time now.</param>
    public GetMyReservationsQueryHandler(IMembershipClient membership, IClassSessionRepository classSessions, IReferenceDataRepository referenceData, TimeProvider clock)
    {
        _membership = membership;
        _classSessions = classSessions;
        _referenceData = referenceData;
        _clock = clock;
    }

    /// <summary>The member's upcoming reservations and waitlist entries.</summary>
    /// <param name="query">The account and the member's token.</param>
    /// <param name="cancellationToken">Stops the calls.</param>
    /// <returns>Both lists by start; empty for an account that is not a member.</returns>
    public async Task<MyReservations> Handle(GetMyReservationsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        MemberLookup member = await _membership.FindMemberAsync(query.AccountId, query.BearerToken, cancellationToken).ConfigureAwait(false);
        if (member.Outcome == MemberLookupOutcome.Unavailable)
        {
            return MyReservations.MembershipUnavailable;
        }

        if (member.Outcome != MemberLookupOutcome.Found)
        {
            return MyReservations.None;
        }

        IReadOnlyList<ClassSession> classSessions = await _classSessions.GetUpcomingForMemberAsync(member.MemberId, _clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        var centers = (await _referenceData.ListCentersAsync(cancellationToken).ConfigureAwait(false))
            .ToDictionary(center => center.Id, center => center.Name);
        var classTypes = (await _referenceData.ListClassTypesAsync(cancellationToken).ConfigureAwait(false))
            .ToDictionary(classType => classType.Id, classType => classType.Name);
        List<ClassSession> byStart = [.. classSessions.OrderBy(classSession => classSession.StartTime)];

        List<MyReservation> reservations = [.. byStart
            .Where(classSession => classSession.Reservations.Any(reservation => reservation.MemberId == member.MemberId))
            .Select(classSession => new MyReservation(
                classSession.Id,
                classTypes.GetValueOrDefault(classSession.ClassTypeId, ""),
                centers.GetValueOrDefault(classSession.CenterId, ""),
                classSession.StartTime))];
        List<MyWaitlistEntry> waitlistEntries = [.. byStart
            .Select(classSession => (ClassSession: classSession, Index: IndexOnWaitlist(classSession, member.MemberId)))
            .Where(entry => entry.Index >= 0)
            .Select(entry => new MyWaitlistEntry(
                entry.ClassSession.Id,
                classTypes.GetValueOrDefault(entry.ClassSession.ClassTypeId, ""),
                centers.GetValueOrDefault(entry.ClassSession.CenterId, ""),
                entry.ClassSession.StartTime,
                entry.Index + 1))];
        return new MyReservations(IsMembershipUnavailable: false, reservations, waitlistEntries);
    }

    // The member's place in the waitlist, 0 for the first, or -1 when the member isn't on it
    private static int IndexOnWaitlist(ClassSession classSession, Guid memberId)
    {
        int index = 0;
        foreach (WaitlistEntry waitlistEntry in classSession.Waitlist)
        {
            if (waitlistEntry.MemberId == memberId)
            {
                return index;
            }

            index++;
        }

        return -1;
    }
}
