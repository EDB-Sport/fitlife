namespace NotificationService.Clients;

/// <summary>Asks Training who a personlig træner's members are (#1118).</summary>
public interface ITrainingClient
{
    /// <summary>The members of the trainer behind the token: one per PT-forløb, with whether it is active.</summary>
    /// <param name="bearerToken">The trainer's own token; Training answers only that trainer's PT-forløb.</param>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>The members, or <see cref="TrainersMembers.Unavailable"/>; never an exception for Training's failures.</returns>
    Task<TrainersMembers> ListTrainersMembersAsync(string bearerToken, CancellationToken cancellationToken);
}
