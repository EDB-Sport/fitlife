namespace BookingService.Application;

/// <summary>Asks who is on a class session (#1024). Staff only.</summary>
/// <param name="ClassSessionId">The class session.</param>
public sealed record GetParticipantsQuery(Guid ClassSessionId);
