namespace TrainingService.Domain;

/// <summary>
/// Helbredsdata (GLOSSARY.md, #1113): health data on a træningspas, the pulse and the weight. Written only while the member's
/// Samtykke to the trainer is given (<see cref="TrainingProgram.RecordHealthData"/>), and read only through the logged read (#1112).
/// </summary>
/// <param name="Pulse">The pulse in beats per minute, or null.</param>
/// <param name="Weight">The weight in kilograms, or null.</param>
public sealed record HealthData(int? Pulse, decimal? Weight)
{
    /// <summary>Helbredsdata from what the trainer measured.</summary>
    /// <param name="pulse">The pulse in beats per minute, or null.</param>
    /// <param name="weight">The weight in kilograms, or null.</param>
    /// <returns>The helbredsdata, or null when there is no value, or a value that is not above 0.</returns>
    public static HealthData? Of(int? pulse, decimal? weight)
    {
        if ((pulse is null && weight is null) || pulse <= 0 || weight <= 0)
        {
            return null;
        }

        return new HealthData(pulse, weight);
    }
}
