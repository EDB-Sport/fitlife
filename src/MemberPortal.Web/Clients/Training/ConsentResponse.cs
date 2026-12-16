namespace MemberPortal.Web.Clients.Training;

/// <summary>A Samtykke the member has given, as Training's <c>GET consents/mine</c> sends it (#1327).</summary>
/// <param name="TrainerId">The account id of the personlige træner it is given to.</param>
/// <param name="GivenAt">When it was given.</param>
public sealed record ConsentResponse(Guid TrainerId, DateTimeOffset GivenAt);
