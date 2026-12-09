namespace MemberPortal.Web.Clients.Training;

/// <summary>One read of the member's helbredsdata, as Training's <c>GET health-data-reads/mine</c> sends it (#1327).</summary>
/// <param name="ReadBy">The account that read them.</param>
/// <param name="ReadAt">When.</param>
public sealed record HealthDataReadResponse(Guid ReadBy, DateTimeOffset ReadAt);
