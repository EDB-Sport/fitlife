namespace MemberPortal.Web.Clients.Training;

/// <summary>A træningspas's træningsdata (#1113), as the Træner writes it and Training sends it back.</summary>
/// <param name="Exercises">The exercises, in order.</param>
/// <param name="Notes">The trainer's notes, or null.</param>
public sealed record TrainingData(IReadOnlyList<Exercise> Exercises, string? Notes);
