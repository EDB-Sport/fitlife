namespace TrainingService.Domain;

/// <summary>A træningspas (GLOSSARY.md): one training session in a PT-forløb, at a time (#1331). Booking books the time itself.</summary>
/// <param name="Id">The træningspas's id.</param>
/// <param name="Start">When it starts.</param>
/// <param name="TrainingData">What was trained, as the trainer wrote it after the træningspas (#1113); null until then.</param>
/// <param name="HealthData">The member's helbredsdata, written only with their Samtykke (#1113); null until then.</param>
public sealed record TrainingSession(Guid Id, DateTimeOffset Start, TrainingData? TrainingData = null, HealthData? HealthData = null);
