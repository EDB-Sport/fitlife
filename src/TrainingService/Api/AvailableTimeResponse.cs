using TrainingService.Domain;

namespace TrainingService.Api;

/// <summary>One ledig tid in a Træner's calendar.</summary>
/// <param name="Id">The time's id.</param>
/// <param name="StartTime">When it starts.</param>
/// <param name="DurationMinutes">How long it lasts, in minutes.</param>
/// <param name="CenterId">The centre the Træner is at.</param>
/// <param name="IsPicked">Whether a member has picked the time, so it can't be removed.</param>
public sealed record AvailableTimeResponse(Guid Id, DateTimeOffset StartTime, int DurationMinutes, Guid CenterId, bool IsPicked)
{
    /// <summary>Makes the response of a ledig tid.</summary>
    /// <param name="time">The time.</param>
    /// <returns>The response.</returns>
    public static AvailableTimeResponse Of(AvailableTime time)
    {
        ArgumentNullException.ThrowIfNull(time);
        return new AvailableTimeResponse(time.Id, time.Start, (int)time.Duration.TotalMinutes, time.CenterId, time.IsPicked);
    }
}
