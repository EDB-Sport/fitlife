namespace TrainingService.Api;

/// <summary>The trainer starts a PT-forløb with this member (#1331).</summary>
/// <param name="MemberId">The member.</param>
public sealed record StartTrainingProgramRequest(Guid MemberId);
