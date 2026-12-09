using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace MemberPortal.Web.Clients.Training;

/// <summary>
/// A Træner's ledige tider (#1110) and PT-forløb (#1331) in Training, reached through the gateway's route <c>api/training</c>, over a typed client. A
/// rejection is a <see cref="ClientResult{T}"/> problem with Training's <c>code</c>; every other failure becomes a
/// <see cref="TrainingUnavailableException"/>.
/// </summary>
/// <param name="http">A client with the gateway's base address and the <see cref="BearerTokenHandler"/>, from <c>IHttpClientFactory</c>.</param>
public sealed class TrainingClient(HttpClient http) : ITrainingClient
{
    private const string AvailableTimesPath = "api/training/available-times";

    private const string ProgramsPath = "api/training/training-programs";

    // The statuses Training says no with, each with a code (contracts/openapi/trainingservice.json). A 403 has none: the token has no role Træner or Admin
    private static readonly HashSet<HttpStatusCode> RejectionStatuses = [HttpStatusCode.BadRequest, HttpStatusCode.NotFound, HttpStatusCode.Conflict];

    /// <inheritdoc />
    public Task<IReadOnlyList<AvailableTimeResponse>> GetMyAvailableTimesAsync(CancellationToken cancellationToken)
    {
        return GetListAsync<AvailableTimeResponse>($"{AvailableTimesPath}/mine", "ledige tider", cancellationToken);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<TrainingProgramResponse>> GetTrainersTrainingProgramsAsync(CancellationToken cancellationToken)
    {
        return GetListAsync<TrainingProgramResponse>(ProgramsPath, "PT-forløb", cancellationToken);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<TrainingProgramResponse>> GetMyTrainingProgramsAsync(CancellationToken cancellationToken)
    {
        return GetListAsync<TrainingProgramResponse>($"{ProgramsPath}/mine", "PT-forløb", cancellationToken);
    }

    /// <inheritdoc />
    public async Task<ClientResult<int?>> StartTrainingProgramAsync(Guid memberId, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(ProgramsPath, UriKind.Relative)) { Content = JsonContent.Create(new { memberId }) };
        return await SendAsync(message, HttpStatusCode.Created, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<ClientResult<int?>> AddTrainingSessionAsync(Guid memberId, DateTimeOffset start, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri($"{ProgramsPath}/{memberId}/sessions", UriKind.Relative)) { Content = JsonContent.Create(new { start }) };
        return await SendAsync(message, HttpStatusCode.Created, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<ClientResult<int?>> AddAvailableTimeAsync(AddAvailableTimeRequest request, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(AvailableTimesPath, UriKind.Relative)) { Content = JsonContent.Create(request) };
        return await SendAsync(message, HttpStatusCode.Created, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<ClientResult<int?>> RemoveAvailableTimeAsync(Guid id, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Delete, new Uri($"{AvailableTimesPath}/{id}", UriKind.Relative));
        return await SendAsync(message, HttpStatusCode.NoContent, cancellationToken).ConfigureAwait(false);
    }

    // The accepted status is ok, a rejection status with a code a problem. Anything else, a 403 among them, is a TrainingUnavailableException
    private async Task<ClientResult<int?>> SendAsync(HttpRequestMessage message, HttpStatusCode accepted, CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await http.SendAsync(message, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == accepted)
            {
                return ClientResult.Ok<int?>(null, response.StatusCode);
            }

            if (RejectionStatuses.Contains(response.StatusCode))
            {
                return ClientResult.Problem<int?>(response.StatusCode, await ProblemDetailsReader.ReadCodeAsync(response, cancellationToken).ConfigureAwait(false));
            }

            throw new TrainingUnavailableException($"Training answered {(int)response.StatusCode}.");
        }
        catch (HttpRequestException exception)
        {
            throw new TrainingUnavailableException("Training can't be reached.", exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            // HttpClient's timeout. The caller's own cancellation passes on untouched
            throw new TrainingUnavailableException("Training didn't answer in time.", exception);
        }
    }

    // A list Training answers with 200; anything else, an empty or unreadable answer among them, is a TrainingUnavailableException
    private async Task<IReadOnlyList<T>> GetListAsync<T>(string path, string what, CancellationToken cancellationToken)
    {
        T[]? items;
        try
        {
            items = await http.GetFromJsonAsync<T[]>(new Uri(path, UriKind.Relative), cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException exception)
        {
            // No connection, or an error status (GetFromJsonAsync checks it)
            throw new TrainingUnavailableException("Training can't be reached, or answered an error.", exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            // HttpClient's timeout. The caller's own cancellation passes on untouched
            throw new TrainingUnavailableException("Training didn't answer in time.", exception);
        }
        catch (JsonException exception)
        {
            throw new TrainingUnavailableException($"Training's answer isn't a list of {what}.", exception);
        }

        if (items is null)
        {
            throw new TrainingUnavailableException("Training's answer is empty.");
        }

        return items;
    }
}
