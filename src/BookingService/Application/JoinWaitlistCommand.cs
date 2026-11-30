namespace BookingService.Application;

/// <summary>A member asks for a waitlist entry on a full class session (#263).</summary>
/// <param name="ClassSessionId">The class session.</param>
/// <param name="AccountId">The account id from the member's token, never from the request body.</param>
/// <param name="BearerToken">The member's token, passed on to Membership unchanged.</param>
public sealed record JoinWaitlistCommand(Guid ClassSessionId, Guid AccountId, string BearerToken);
