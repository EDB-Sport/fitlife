namespace MemberPortal.Web.Clients.Training;

/// <summary>One ledig tid in a Træner's calendar, as Training's <c>GET available-times/mine</c> sends it (#1110).</summary>
/// <param name="Id">The ledig tid's id.</param>
/// <param name="StartTime">When it starts, as Training sends it (UTC); pages show it in Danish time (<c>DanishTime</c>, #1336).</param>
/// <param name="DurationMinutes">How long it lasts, in minutes.</param>
/// <param name="CenterId">The centre the Træner is at.</param>
/// <param name="IsPicked">Whether a member has picked it. A picked time can't be removed.</param>
public sealed record AvailableTimeResponse(Guid Id, DateTimeOffset StartTime, int DurationMinutes, Guid CenterId, bool IsPicked);
