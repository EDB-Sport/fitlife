namespace MemberPortal.Web.DevTools;

/// <summary>What one service's <c>/health</c> answered, as the status page shows it (#714, #716).</summary>
/// <param name="Name">The service's name in <c>DevTools:HealthUrls</c>.</param>
/// <param name="IsUp">True when <c>/health</c> answered with a success status.</param>
/// <param name="ResponseTime">How long the answer took; null when there was no answer.</param>
/// <param name="Version">The version <c>/health</c> answered with; null when the answer had none.</param>
public sealed record ServiceStatus(string Name, bool IsUp, TimeSpan? ResponseTime, string? Version = null);
