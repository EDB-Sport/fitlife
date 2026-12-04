namespace BookingService.Application;

/// <summary>Asks for one class session by its id (#1293), wherever its start. No login needed, as the class schedule.</summary>
/// <param name="ClassSessionId">The class session.</param>
public sealed record GetClassSessionQuery(Guid ClassSessionId);
