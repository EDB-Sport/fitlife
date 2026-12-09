using TrainingService.Domain;

namespace TrainingService.Api;

/// <summary>A PT-forløb with its træningspas, by start (#1331).</summary>
/// <param name="MemberId">The member.</param>
/// <param name="TrainerId">The personlige træner's account id.</param>
/// <param name="StartedAt">When the trainer started it.</param>
/// <param name="Sessions">Its træningspas, by start.</param>
public sealed record TrainingProgramResponse(Guid MemberId, Guid TrainerId, DateTimeOffset StartedAt, IReadOnlyList<TrainingSessionResponse> Sessions)
{
    /// <summary>The answer for a PT-forløb.</summary>
    /// <param name="program">The PT-forløb.</param>
    /// <returns>The answer.</returns>
    public static TrainingProgramResponse Of(TrainingProgram program)
    {
        ArgumentNullException.ThrowIfNull(program);
        return new TrainingProgramResponse(program.MemberId, program.TrainerId, program.StartedAt, [.. program.Sessions.Select(TrainingSessionResponse.Of)]);
    }
}
