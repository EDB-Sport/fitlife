namespace BookingService.Application;

/// <summary>A Træner or an Admin changes how many members can have a reservation on a class session (#1029).</summary>
/// <param name="ClassSessionId">The class session.</param>
/// <param name="NewCapacity">How many members can have a reservation from now on.</param>
public sealed record ChangeClassSessionCapacityCommand(Guid ClassSessionId, int NewCapacity);
