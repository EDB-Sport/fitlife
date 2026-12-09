namespace TrainingService.Api;

/// <summary>The træningspas a request writes on, from the route: the member's PT-forløb and the træningspas (#1113).</summary>
/// <param name="MemberId">The member, whose PT-forløb with the token's trainer holds the træningspas.</param>
/// <param name="SessionId">The træningspas.</param>
public sealed record TrainingSessionAddress(Guid MemberId, Guid SessionId);
