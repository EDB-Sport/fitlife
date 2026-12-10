namespace MemberPortal.Web.Clients.Training;

/// <summary>The body of Training's <c>POST available-times</c> (#1110).</summary>
/// <param name="StartTime">When the ledig tid starts.</param>
/// <param name="DurationMinutes">How long it lasts, in minutes.</param>
/// <param name="CenterId">The centre the Træner is at.</param>
public sealed record AddAvailableTimeRequest(DateTimeOffset StartTime, int DurationMinutes, Guid CenterId);
