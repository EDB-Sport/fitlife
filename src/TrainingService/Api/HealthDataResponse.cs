namespace TrainingService.Api;

/// <summary>A member's helbredsdata, as the trainer with their Samtykke reads them (#1112). The entries come with #1113.</summary>
/// <param name="MemberId">The member.</param>
/// <param name="ReadAt">When this read was logged.</param>
public sealed record HealthDataResponse(Guid MemberId, DateTimeOffset ReadAt);
