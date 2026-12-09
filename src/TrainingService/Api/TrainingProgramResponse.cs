using TrainingService.Domain;

namespace TrainingService.Api;

/// <summary>A PT-forløb with its træningspas, by start (#1331), and whether it is active (#1115).</summary>
/// <param name="MemberId">The member.</param>
/// <param name="TrainerId">The personlige træner's account id.</param>
/// <param name="StartedAt">When the trainer started it.</param>
/// <param name="Sessions">Its træningspas, by start.</param>
/// <param name="Active">Whether it is active: started, or with a træningspas, less than four weeks ago or later; otherwise former (#1115).</param>
public sealed record TrainingProgramResponse(Guid MemberId, Guid TrainerId, DateTimeOffset StartedAt, IReadOnlyList<TrainingSessionResponse> Sessions, bool Active)
{
    /// <summary>The answer for a PT-forløb.</summary>
    /// <param name="program">The PT-forløb.</param>
    /// <param name="now">Now, for whether it is active.</param>
    /// <returns>The answer.</returns>
    public static TrainingProgramResponse Of(TrainingProgram program, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(program);
        return new TrainingProgramResponse(program.MemberId, program.TrainerId, program.StartedAt, [.. program.Sessions.Select(TrainingSessionResponse.Of)], program.IsActive(now));
    }

    /// <summary>The answer for a PT-forløb on the member's own list or export, with the helbredsdata of its træningspas (#1114).</summary>
    /// <param name="program">The PT-forløb.</param>
    /// <param name="now">Now, for whether it is active.</param>
    /// <returns>The answer.</returns>
    public static TrainingProgramResponse ForMember(TrainingProgram program, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(program);
        return new TrainingProgramResponse(program.MemberId, program.TrainerId, program.StartedAt, [.. program.Sessions.Select(TrainingSessionResponse.ForMember)], program.IsActive(now));
    }
}
