namespace MemberPortal.Web.Clients.Training;

/// <summary>A Træner's calendar of ledige tider (#1110) and PT-forløb (#1331) in Training, reached through the gateway's route <c>api/training</c>.</summary>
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

    /// <summary>The logged-in Træner's PT-forløb, the first started first (#1331).</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The PT-forløb.</returns>
    /// <exception cref="TrainingUnavailableException">Training can't be reached, or answered an error.</exception>
    Task<IReadOnlyList<TrainingProgramResponse>> GetTrainersTrainingProgramsAsync(CancellationToken cancellationToken);

    /// <summary>The logged-in member's own PT-forløb (#1331).</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The PT-forløb.</returns>
    /// <exception cref="TrainingUnavailableException">Training can't be reached, or answered an error.</exception>
    Task<IReadOnlyList<TrainingProgramResponse>> GetMyTrainingProgramsAsync(CancellationToken cancellationToken);

    /// <summary>The logged-in Træner starts a PT-forløb with the member (#1331).</summary>
    /// <param name="memberId">The member.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Ok, or a problem with Training's <c>code</c>.</returns>
    /// <exception cref="TrainingUnavailableException">Training can't be reached, or answered something else.</exception>
    Task<ClientResult<int?>> StartTrainingProgramAsync(Guid memberId, CancellationToken cancellationToken);

    /// <summary>The logged-in Træner adds a træningspas to their PT-forløb with the member (#1331).</summary>
    /// <param name="memberId">The member.</param>
    /// <param name="start">When the træningspas starts.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Ok, or a problem with Training's <c>code</c>.</returns>
    /// <exception cref="TrainingUnavailableException">Training can't be reached, or answered something else.</exception>
    Task<ClientResult<int?>> AddTrainingSessionAsync(Guid memberId, DateTimeOffset start, CancellationToken cancellationToken);
}
