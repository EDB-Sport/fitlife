namespace MemberPortal.Web.Clients.Booking;

/// <summary>Who is on a class session, Booking's answer to <c>GET class-sessions/{id}/participants</c> (#1024).</summary>
/// <param name="Reservations">The members with a reservation.</param>
/// <param name="WaitlistEntries">The waitlist, first in line first.</param>
public sealed record ParticipantsResponse(IReadOnlyList<ParticipantReservationResponse> Reservations, IReadOnlyList<ParticipantWaitlistEntryResponse> WaitlistEntries)
{
    /// <summary>Every member on the class session, for asking Membership for their names.</summary>
    /// <returns>The member ids.</returns>
    public IEnumerable<Guid> MemberIds()
    {
        return Reservations.Select(reservation => reservation.MemberId).Concat(WaitlistEntries.Select(entry => entry.MemberId));
    }
}
