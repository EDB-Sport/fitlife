namespace MemberPortal.Web.Clients.Training;

/// <summary>
/// A træningspas in a PT-forløb, as Training sends it (#1331), with its træningsdata once written (#1113) and, on the member's own
/// list only, their helbredsdata (#1114).
/// </summary>
/// <param name="Id">The træningspas's id.</param>
/// <param name="Start">When it starts, as Training sends it (UTC); pages show it in Danish time (<c>DanishTime</c>, #1336).</param>
/// <param name="TrainingData">What was trained, or null until the Træner writes it.</param>
/// <param name="HealthData">The member's helbredsdata, only on the member's own list; otherwise null.</param>
public sealed record TrainingSessionResponse(Guid Id, DateTimeOffset Start, TrainingData? TrainingData = null, HealthData? HealthData = null);
