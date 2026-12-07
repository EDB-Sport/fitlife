namespace TrainingService.Api;

/// <summary>The trainer adds a træningspas at this time (#1331).</summary>
/// <param name="Start">When it starts; a request without one is refused with 400 <c>SessionStartMissing</c>.</param>
public sealed record AddTrainingSessionRequest(DateTimeOffset? Start);
