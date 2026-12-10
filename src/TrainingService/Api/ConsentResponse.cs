namespace TrainingService.Api;

/// <summary>A Samtykke the member has given (#1112).</summary>
/// <param name="TrainerId">The account id of the personlige træner it is given to.</param>
/// <param name="GivenAt">When it was given.</param>
public sealed record ConsentResponse(Guid TrainerId, DateTimeOffset GivenAt);
