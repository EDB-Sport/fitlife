using FitLife.Health;

namespace BookingService.Application;

/// <summary>What Membership said about an account: found, not a member, or unavailable.</summary>
/// <param name="Outcome">Which of the three it is.</param>
/// <param name="MemberId">The member id when found, otherwise <see cref="Guid.Empty"/>.</param>
/// <param name="IsActive">Whether the membership gives the right to book today.</param>
/// <param name="PausedFrom">The first day of a pause period that is running or still to come, or null (#537).</param>
/// <param name="PausedTo">The last day of that pause period, or null.</param>
public sealed record MemberLookup(MemberLookupOutcome Outcome, Guid MemberId, bool IsActive, DateOnly? PausedFrom = null, DateOnly? PausedTo = null)
{
    /// <summary>Gets the answer for an account that is not a member (Membership answered 404).</summary>
    public static MemberLookup NotAMember { get; } = new(MemberLookupOutcome.NotAMember, Guid.Empty, IsActive: false);

    /// <summary>Gets the answer when Membership gave none we can use: 5xx after the retries, a time-out, an open circuit, no connection.</summary>
    public static MemberLookup Unavailable { get; } = new(MemberLookupOutcome.Unavailable, Guid.Empty, IsActive: false);

    /// <summary>The account is a member.</summary>
    /// <param name="memberId">The member id.</param>
    /// <param name="isActive">Whether the membership is active today.</param>
    /// <param name="pausedFrom">The first day of a pause period that is running or still to come, or null.</param>
    /// <param name="pausedTo">The last day of that pause period, or null.</param>
    /// <returns>The answer.</returns>
    public static MemberLookup Found(Guid memberId, bool isActive, DateOnly? pausedFrom = null, DateOnly? pausedTo = null)
    {
        return new MemberLookup(MemberLookupOutcome.Found, memberId, isActive, pausedFrom, pausedTo);
    }

    /// <summary>
    /// Whether a class session that starts then falls inside the pause period, both days included; its day is the Danish date of
    /// its start (#537, #1296). Inside it the member can't reserve a seat or join the waitlist, also before the pause has started.
    /// </summary>
    /// <param name="startTime">When the class session starts.</param>
    /// <returns>True when the class session's day is inside the pause period; false when there is none.</returns>
    public bool IsPausedOn(DateTimeOffset startTime)
    {
        DateOnly day = DanishDate.Of(startTime);
        return day >= PausedFrom && day <= PausedTo;
    }
}
