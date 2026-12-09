using System.Text.Json.Serialization;

namespace TrainingService.Api;

/// <summary>What a Træner sends to add a ledig tid.</summary>
/// <param name="StartTime">When the time starts: a date and a time with an offset, after now.</param>
/// <param name="DurationMinutes">How long it lasts, from 1 to 240 minutes.</param>
/// <param name="CenterId">The centre the Træner is at.</param>
public sealed record AddAvailableTimeRequest(
    [property: JsonRequired] DateTimeOffset StartTime,
    [property: JsonRequired] int DurationMinutes,
    [property: JsonRequired] Guid CenterId);
