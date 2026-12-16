using TrainingService.Domain;

namespace TrainingService.Api;

/// <summary>
/// A træningspas in a PT-forløb (#1331), with its træningsdata once written (#1113). Its helbredsdata are only in the member's
/// own list and export (#1114): a trainer reads them only through the logged read of <c>GET /members/{memberId}/health-data</c> (#1112).
/// </summary>
/// <param name="Id">The træningspas's id.</param>
/// <param name="Start">When it starts.</param>
/// <param name="TrainingData">What was trained, or null until the trainer writes it.</param>
/// <param name="HealthData">The member's helbredsdata, only in the member's own list and export; otherwise null.</param>
public sealed record TrainingSessionResponse(Guid Id, DateTimeOffset Start, TrainingDataResponse? TrainingData, HealthDataValuesResponse? HealthData)
{
    /// <summary>The answer for a træningspas in a trainer's list, without its helbredsdata.</summary>
    /// <param name="session">The træningspas.</param>
    /// <returns>The answer.</returns>
    public static TrainingSessionResponse Of(TrainingSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return new TrainingSessionResponse(session.Id, session.Start, session.TrainingData is { } data ? TrainingDataResponse.Of(data) : null, null);
    }

    /// <summary>The answer for a træningspas in the member's own list or export, with their helbredsdata (#1114).</summary>
    /// <param name="session">The træningspas.</param>
    /// <returns>The answer.</returns>
    public static TrainingSessionResponse ForMember(TrainingSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        HealthDataValuesResponse? health = null;
        if (session.HealthData is { } data)
        {
            health = new HealthDataValuesResponse(data.Pulse, data.Weight);
        }

        return Of(session) with { HealthData = health };
    }
}
