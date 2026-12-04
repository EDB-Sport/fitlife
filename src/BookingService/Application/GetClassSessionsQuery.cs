namespace BookingService.Application;

/// <summary>Asks for the class schedule: the class sessions of a window of days (#254, #1205).</summary>
/// <param name="CenterId">The centre, or null for every centre.</param>
/// <param name="ClassTypeId">The class type, or null for every class type (#1030).</param>
/// <param name="From">The window's first day, or null for today.</param>
/// <param name="To">The window's last day, or null for 27 days after <paramref name="From"/>: the 28 days a member can reserve ahead.</param>
public sealed record GetClassSessionsQuery(Guid? CenterId, Guid? ClassTypeId = null, DateOnly? From = null, DateOnly? To = null);
