namespace TrainingService.Domain;

/// <summary>One read of a member's helbredsdata, for the member's log: who read them, and when (#1112, principle P4).</summary>
/// <param name="MemberId">The member whose helbredsdata were read.</param>
/// <param name="ReadBy">The account that read them.</param>
/// <param name="ReadAt">When.</param>
public sealed record HealthDataRead(Guid MemberId, Guid ReadBy, DateTimeOffset ReadAt);
