namespace BookingService.Application;

/// <summary>
/// Booking's copy of a Medlemskab opsagt (<c>MembershipCancelled</c>, #913): the member keeps the right to book until the
/// membership ends after the last training day, so Booking keeps the day and frees the seats after it only once it has passed
/// (<see cref="EndCancelledMembershipsHandler"/>).
/// </summary>
/// <param name="MemberId">The member, by Membership's member id.</param>
/// <param name="LastTrainingDay">The membership's last training day; it ends the day after.</param>
public sealed record CancelledMembership(Guid MemberId, DateOnly LastTrainingDay);
