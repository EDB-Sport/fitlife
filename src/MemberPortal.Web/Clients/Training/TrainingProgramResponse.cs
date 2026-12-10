namespace MemberPortal.Web.Clients.Training;

/// <summary>A PT-forløb with its træningspas, as Training's <c>GET training-programs</c> and <c>training-programs/mine</c> send it (#1331).</summary>
/// <param name="MemberId">The member.</param>
/// <param name="TrainerId">The personlige træner's account id.</param>
/// <param name="StartedAt">When the trainer started it.</param>
/// <param name="Sessions">Its træningspas, by start.</param>
/// <param name="Active">Whether it is active, so the Træner sees the member among their active members, not the former ones (#1115).</param>
public sealed record TrainingProgramResponse(Guid MemberId, Guid TrainerId, DateTimeOffset StartedAt, IReadOnlyList<TrainingSessionResponse> Sessions, bool Active);
