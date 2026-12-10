using BookingService.Domain;

namespace BookingService.Application;

/// <summary>A Træner or an Admin cancels a class session (#239): it will not take place.</summary>
/// <param name="ClassSessionId">The class session.</param>
/// <param name="By">Who asks; a Træner changes only their own (#1143).</param>
public sealed record CancelClassSessionCommand(Guid ClassSessionId, StaffAccount By);
