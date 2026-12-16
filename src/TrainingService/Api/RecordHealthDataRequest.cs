namespace TrainingService.Api;

/// <summary>The member's helbredsdata on a træningspas, as the trainer writes them (#1113). At least one, each above 0.</summary>
/// <param name="Pulse">The pulse in beats per minute.</param>
/// <param name="Weight">The weight in kilograms.</param>
public sealed record RecordHealthDataRequest(int? Pulse, decimal? Weight);
