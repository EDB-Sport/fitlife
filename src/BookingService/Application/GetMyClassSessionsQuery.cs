namespace BookingService.Application;

/// <summary>Asks which upcoming class sessions an account leads, and who is on them (#1143).</summary>
/// <param name="AccountId">The Træner's account.</param>
public sealed record GetMyClassSessionsQuery(string AccountId);
