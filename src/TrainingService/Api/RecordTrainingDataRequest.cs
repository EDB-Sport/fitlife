namespace TrainingService.Api;

/// <summary>What was trained on a træningspas, as the trainer writes it (#1113).</summary>
/// <param name="Exercises">The exercises, in order; none is fine when there are notes.</param>
/// <param name="Notes">The trainer's notes.</param>
public sealed record RecordTrainingDataRequest(IReadOnlyList<ExerciseRequest>? Exercises, string? Notes);
