namespace TrainingService.Api;

/// <summary>One exercise of the træningsdata (#1113).</summary>
/// <param name="Name">The exercise.</param>
/// <param name="Sets">How many sets, at least 1.</param>
/// <param name="Repetitions">How many repetitions in each set, at least 1.</param>
/// <param name="Load">The load in kilograms, 0 or more.</param>
public sealed record ExerciseRequest(string? Name, int Sets, int Repetitions, decimal Load);
