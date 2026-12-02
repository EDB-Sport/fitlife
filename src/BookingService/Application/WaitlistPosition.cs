namespace BookingService.Application;

/// <summary>A member's place on a waitlist (#1024).</summary>
/// <param name="MemberId">The member.</param>
/// <param name="Position">The place in line, 1 for the first.</param>
public sealed record WaitlistPosition(Guid MemberId, int Position);
