namespace MemberPortal.Web.Clients.Training;

/// <summary>A træningspas in a PT-forløb, as Training sends it (#1331).</summary>
/// <param name="Id">The træningspas's id.</param>
/// <param name="Start">When it starts, as Training sends it, with no time zone conversion.</param>
public sealed record TrainingSessionResponse(Guid Id, DateTimeOffset Start);
