namespace TrainingService.Api;

/// <summary>The helbredsdata on a træningspas, as the member sees them on their own list and export (#1114).</summary>
/// <param name="Pulse">The pulse in beats per minute, or null.</param>
/// <param name="Weight">The weight in kilograms, or null.</param>
public sealed record HealthDataValuesResponse(int? Pulse, decimal? Weight);
