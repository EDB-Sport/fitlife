namespace TrainingService.Api;

/// <summary>One read of the member's helbredsdata, in the member's log (#1112).</summary>
/// <param name="ReadBy">The account that read them.</param>
/// <param name="ReadAt">When.</param>
public sealed record HealthDataReadResponse(Guid ReadBy, DateTimeOffset ReadAt);
