using BookingService.Domain;

namespace BookingService.Application;

/// <summary>Who is on a class session (#1024). Booking knows a member by id only.</summary>
/// <param name="ReservedMemberIds">The members who have a reservation, in the order they were made.</param>
/// <param name="WaitlistEntries">The members on the waitlist, by position.</param>
public sealed record Participants(IReadOnlyList<Guid> ReservedMemberIds, IReadOnlyList<WaitlistPosition> WaitlistEntries)
{
    /// <summary>Who is on the class session.</summary>
    /// <param name="classSession">The class session.</param>
    public static Participants Of(ClassSession classSession)
    {
        ArgumentNullException.ThrowIfNull(classSession);
        return new Participants(
            [.. classSession.Reservations.Select(reservation => reservation.MemberId)],
            [.. classSession.Waitlist.Select((waitlistEntry, index) => new WaitlistPosition(waitlistEntry.MemberId, index + 1))]);
    }
}
