namespace MemberPortal.Web.Clients.Training;

/// <summary>A træningspas in a PT-forløb, as Training sends it (#1331), with its træningsdata once written (#1113).</summary>
/// <param name="Id">The træningspas's id.</param>
/// <param name="Start">When it starts, as Training sends it, with no time zone conversion.</param>
/// <param name="TrainingData">What was trained, or null until the Træner writes it.</param>
public sealed record TrainingSessionResponse(Guid Id, DateTimeOffset Start, TrainingData? TrainingData = null);
