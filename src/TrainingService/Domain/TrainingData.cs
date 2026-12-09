namespace TrainingService.Domain;

/// <summary>
/// Træningsdata (GLOSSARY.md, #1113): what was trained on a træningspas, its exercises and the trainer's notes. A value object:
/// two are equal when they hold the same exercises in the same order and the same notes.
/// </summary>
public sealed class TrainingData : IEquatable<TrainingData>
{
    private TrainingData(IReadOnlyList<Exercise> exercises, string? notes)
    {
        Exercises = exercises;
        Notes = notes;
    }

    /// <summary>Gets the exercises, in the order the trainer wrote them.</summary>
    public IReadOnlyList<Exercise> Exercises { get; }

    /// <summary>Gets the trainer's notes, or null.</summary>
    public string? Notes { get; }

    /// <summary>Træningsdata from the trainer's exercises and notes.</summary>
    /// <param name="exercises">The exercises; each needs a name, at least one set and repetition, and no negative load.</param>
    /// <param name="notes">The notes; blank is none.</param>
    /// <returns>The træningsdata, or null when an exercise is incomplete or there is neither an exercise nor a note.</returns>
    public static TrainingData? Of(IReadOnlyList<Exercise> exercises, string? notes)
    {
        ArgumentNullException.ThrowIfNull(exercises);
        string? note = null;
        if (!string.IsNullOrWhiteSpace(notes))
        {
            note = notes.Trim();
        }

        if (!exercises.All(exercise => exercise.IsComplete) || (exercises.Count == 0 && note is null))
        {
            return null;
        }

        return new TrainingData([.. exercises.Select(exercise => exercise with { Name = exercise.Name.Trim() })], note);
    }

    /// <inheritdoc />
    public bool Equals(TrainingData? other)
    {
        return other is not null && string.Equals(Notes, other.Notes, StringComparison.Ordinal) && Exercises.SequenceEqual(other.Exercises);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj)
    {
        return Equals(obj as TrainingData);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        hash.Add(Notes, StringComparer.Ordinal);
        foreach (Exercise exercise in Exercises)
        {
            hash.Add(exercise);
        }

        return hash.ToHashCode();
    }
}
