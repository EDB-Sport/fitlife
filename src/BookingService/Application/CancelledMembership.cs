namespace BookingService.Application;

/// <summary>
/// Booking's copy of a Medlemskab opsagt (<c>MembershipCancelled</c>, #913): the member keeps the right to book until the
/// membership ends after the last training day, so Booking keeps the day and frees the seats after it only once it has passed
/// (<see cref="EndCancelledMembershipsHandler"/>).
/// </summary>
/// <param name="MemberId">The member, by Membership's member id.</param>
/// <param name="LastTrainingDay">The membership's last training day; it ends the day after.</param>
/// <param name="CancelledAt">
/// When the member cancelled (#1289), so a withdrawal after it takes it back whichever event Booking handles first (#1290);
/// null for one kept before that.
/// </param>
public sealed record CancelledMembership(Guid MemberId, DateOnly LastTrainingDay, DateTimeOffset? CancelledAt = null);
