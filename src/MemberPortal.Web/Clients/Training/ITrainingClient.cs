namespace MemberPortal.Web.Clients.Training;

/// <summary>A Træner's calendar of ledige tider in Training (#1110), reached through the gateway's route <c>api/training</c>.</summary>
public interface ITrainingClient
{
    /// <summary>The logged-in Træner's upcoming ledige tider, in order.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The times.</returns>
    /// <exception cref="TrainingUnavailableException">Training can't be reached, or answered an error.</exception>
    Task<IReadOnlyList<AvailableTimeResponse>> GetMyAvailableTimesAsync(CancellationToken cancellationToken);

    /// <summary>Puts a ledig tid into the logged-in Træner's calendar.</summary>
    /// <param name="request">The time.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Ok, or a problem with Training's <c>code</c>.</returns>
    /// <exception cref="TrainingUnavailableException">Training can't be reached, or answered something else.</exception>
    Task<ClientResult<int?>> AddAvailableTimeAsync(AddAvailableTimeRequest request, CancellationToken cancellationToken);

    /// <summary>Removes a ledig tid nobody has picked from the logged-in Træner's calendar.</summary>
    /// <param name="id">The ledig tid's id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Ok, or a problem with Training's <c>code</c>.</returns>
    /// <exception cref="TrainingUnavailableException">Training can't be reached, or answered something else.</exception>
    Task<ClientResult<int?>> RemoveAvailableTimeAsync(Guid id, CancellationToken cancellationToken);
}
