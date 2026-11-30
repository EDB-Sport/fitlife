namespace BookingService.Application;

/// <summary>The answer to <see cref="GetMyReservationsQuery"/> (#265): both lists by start, or Membership unavailable.</summary>
/// <param name="IsMembershipUnavailable">Membership gave no usable answer, so Booking can't tell who the member is; both lists are empty.</param>
/// <param name="Reservations">The member's upcoming reservations, by start.</param>
/// <param name="WaitlistEntries">The member's upcoming waitlist entries, by start.</param>
public sealed record MyReservations(bool IsMembershipUnavailable, IReadOnlyList<MyReservation> Reservations, IReadOnlyList<MyWaitlistEntry> WaitlistEntries)
{
    /// <summary>Gets the answer for an account that is not a member: two empty lists.</summary>
    public static MyReservations None { get; } = new(IsMembershipUnavailable: false, [], []);

    /// <summary>Gets the answer when Membership is unavailable.</summary>
    public static MyReservations MembershipUnavailable { get; } = new(IsMembershipUnavailable: true, [], []);
}
