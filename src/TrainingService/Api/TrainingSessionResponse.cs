using TrainingService.Domain;

namespace TrainingService.Api;

/// <summary>A træningspas in a PT-forløb (#1331).</summary>
/// <param name="Id">The træningspas's id.</param>
/// <param name="Start">When it starts.</param>
public sealed record TrainingSessionResponse(Guid Id, DateTimeOffset Start)
{
    /// <summary>The answer for a træningspas.</summary>
    /// <param name="session">The træningspas.</param>
    /// <returns>The answer.</returns>
    public static TrainingSessionResponse Of(TrainingSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return new TrainingSessionResponse(session.Id, session.Start);
    }
}
