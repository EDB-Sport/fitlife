namespace MemberPortal.Web.Clients.Training;

/// <summary>One exercise of the træningsdata (#1113).</summary>
/// <param name="Name">The exercise.</param>
/// <param name="Sets">How many sets.</param>
/// <param name="Repetitions">How many repetitions in each set.</param>
/// <param name="Load">The load in kilograms; 0 for the body's own weight.</param>
public sealed record Exercise(string Name, int Sets, int Repetitions, decimal Load);
