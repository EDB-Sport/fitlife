namespace TrainingService.Domain;

/// <summary>One exercise of a træningspas's træningsdata (#1113): what was trained, in how many sets of how many repetitions, at what load.</summary>
/// <param name="Name">The exercise, e.g. Squat.</param>
/// <param name="Sets">How many sets.</param>
/// <param name="Repetitions">How many repetitions in each set.</param>
/// <param name="Load">The load in kilograms; 0 for an exercise with the body's own weight.</param>
public sealed record Exercise(string Name, int Sets, int Repetitions, decimal Load)
{
    /// <summary>Gets a value indicating whether it can be træningsdata: a name, at least one set and repetition, and no negative load.</summary>
    internal bool IsComplete => !string.IsNullOrWhiteSpace(Name) && Sets >= 1 && Repetitions >= 1 && Load >= 0;
}
