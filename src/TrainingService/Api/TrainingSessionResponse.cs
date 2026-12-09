using TrainingService.Domain;

namespace TrainingService.Api;

/// <summary>
/// A træningspas in a PT-forløb (#1331), with its træningsdata once written (#1113). Its helbredsdata are never in it: a trainer
/// reads them only through the logged read of <c>GET /members/{memberId}/health-data</c> (#1112).
/// </summary>
/// <param name="Id">The træningspas's id.</param>
/// <param name="Start">When it starts.</param>
/// <param name="TrainingData">What was trained, or null until the trainer writes it.</param>
public sealed record TrainingSessionResponse(Guid Id, DateTimeOffset Start, TrainingDataResponse? TrainingData)
{
    /// <summary>The answer for a træningspas.</summary>
    /// <param name="session">The træningspas.</param>
    /// <returns>The answer.</returns>
    public static TrainingSessionResponse Of(TrainingSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return new TrainingSessionResponse(session.Id, session.Start, session.TrainingData is { } data ? TrainingDataResponse.Of(data) : null);
    }
}
