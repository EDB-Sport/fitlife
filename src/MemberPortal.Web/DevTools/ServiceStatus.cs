namespace MemberPortal.Web.DevTools;

/// <summary>What one service's <c>/health</c> answered, as the status page shows it (#714).</summary>
/// <param name="Name">The service's name in <c>DevTools:HealthUrls</c>.</param>
/// <param name="IsUp">True when <c>/health</c> answered with a success status.</param>
/// <param name="ResponseTime">How long the answer took; null when there was no answer.</param>
public sealed record ServiceStatus(string Name, bool IsUp, TimeSpan? ResponseTime);
