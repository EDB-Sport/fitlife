namespace TrainingService.Domain;

/// <summary>A træningspas (GLOSSARY.md): one training session in a PT-forløb, at a time (#1331). Booking books the time itself.</summary>
/// <param name="Id">The træningspas's id.</param>
/// <param name="Start">When it starts.</param>
public sealed record TrainingSession(Guid Id, DateTimeOffset Start);
