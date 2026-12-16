using TrainingService.Domain;

namespace TrainingService.Api;

/// <summary>The træningsdata of a træningspas (#1113).</summary>
/// <param name="Exercises">The exercises, in the order the trainer wrote them.</param>
/// <param name="Notes">The trainer's notes, or null.</param>
public sealed record TrainingDataResponse(IReadOnlyList<ExerciseResponse> Exercises, string? Notes)
{
    /// <summary>The answer for træningsdata.</summary>
    /// <param name="data">The træningsdata.</param>
    /// <returns>The answer.</returns>
    public static TrainingDataResponse Of(TrainingData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return new TrainingDataResponse([.. data.Exercises.Select(exercise => new ExerciseResponse(exercise.Name, exercise.Sets, exercise.Repetitions, exercise.Load))], data.Notes);
    }
}
