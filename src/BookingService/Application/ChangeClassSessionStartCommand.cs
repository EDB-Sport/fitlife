using BookingService.Domain;

namespace BookingService.Application;

/// <summary>A Træner or an Admin moves a class session to a new start time (#241).</summary>
/// <param name="ClassSessionId">The class session.</param>
/// <param name="NewStart">When it starts from now on.</param>
/// <param name="By">Who asks; a Træner changes only their own (#1143).</param>
public sealed record ChangeClassSessionStartCommand(Guid ClassSessionId, DateTimeOffset NewStart, StaffAccount By);
