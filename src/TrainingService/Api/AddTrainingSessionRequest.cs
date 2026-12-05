namespace TrainingService.Api;

/// <summary>The trainer adds a træningspas at this time (#1331).</summary>
/// <param name="Start">When it starts.</param>
public sealed record AddTrainingSessionRequest(DateTimeOffset Start);
