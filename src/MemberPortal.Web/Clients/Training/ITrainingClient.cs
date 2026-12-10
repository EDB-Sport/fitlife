namespace MemberPortal.Web.Clients.Training;

/// <summary>
/// A Træner's calendar of ledige tider (#1110), the PT-forløb (#1331) and a member's Samtykke and log of helbredsdata
/// reads (#1327) in Training, reached through the gateway's route <c>api/training</c>.
/// </summary>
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

    /// <summary>The logged-in Træner writes what was trained on a træningspas of their PT-forløb with the member (#1113).</summary>
    /// <param name="memberId">The member.</param>
    /// <param name="sessionId">The træningspas.</param>
    /// <param name="data">The træningsdata; they replace what was written before.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Ok, or a problem with Training's <c>code</c>.</returns>
    /// <exception cref="TrainingUnavailableException">Training can't be reached, or answered something else.</exception>
    Task<ClientResult<int?>> RecordTrainingDataAsync(Guid memberId, Guid sessionId, TrainingData data, CancellationToken cancellationToken);

    /// <summary>
    /// The logged-in Træner writes the member's helbredsdata on a træningspas (#1113). Without the member's Samtykke Training answers
    /// 403 <c>ConsentNotGiven</c>, which is a problem here, not a failure.
    /// </summary>
    /// <param name="memberId">The member.</param>
    /// <param name="sessionId">The træningspas.</param>
    /// <param name="data">The helbredsdata; they replace what was written before.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Ok, or a problem with Training's <c>code</c>.</returns>
    /// <exception cref="TrainingUnavailableException">Training can't be reached, or answered something else.</exception>
    Task<ClientResult<int?>> RecordHealthDataAsync(Guid memberId, Guid sessionId, HealthData data, CancellationToken cancellationToken);

    /// <summary>
    /// The logged-in member's export of all their træningsdata and helbredsdata, the JSON file as Training sends it (#1114).
    /// Training logs it as a read of their helbredsdata.
    /// </summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The file's bytes.</returns>
    /// <exception cref="TrainingUnavailableException">Training can't be reached, or answered anything but 200.</exception>
    Task<byte[]> GetMyTrainingDataExportAsync(CancellationToken cancellationToken);

    /// <summary>The Samtykke the logged-in member has given now, the oldest first (#1327).</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The consents.</returns>
    /// <exception cref="TrainingUnavailableException">Training can't be reached, or answered an error.</exception>
    Task<IReadOnlyList<ConsentResponse>> GetMyConsentsAsync(CancellationToken cancellationToken);

    /// <summary>The logged-in member gives their Samtykke to share helbredsdata with the personlige træner (#1327).</summary>
    /// <param name="trainerId">The trainer's account id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Ok, or a problem with Training's <c>code</c>.</returns>
    /// <exception cref="TrainingUnavailableException">Training can't be reached, or answered something else.</exception>
    Task<ClientResult<int?>> GiveConsentAsync(Guid trainerId, CancellationToken cancellationToken);

    /// <summary>The logged-in member withdraws their Samtykke to the personlige træner (#1327).</summary>
    /// <param name="trainerId">The trainer's account id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Ok, or a problem with Training's <c>code</c>.</returns>
    /// <exception cref="TrainingUnavailableException">Training can't be reached, or answered something else.</exception>
    Task<ClientResult<int?>> WithdrawConsentAsync(Guid trainerId, CancellationToken cancellationToken);

    /// <summary>Who read the logged-in member's helbredsdata, and when, the newest first (#1327).</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The reads.</returns>
    /// <exception cref="TrainingUnavailableException">Training can't be reached, or answered an error.</exception>
    Task<IReadOnlyList<HealthDataReadResponse>> GetMyHealthDataReadsAsync(CancellationToken cancellationToken);
}
