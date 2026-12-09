using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace MemberPortal.Web.Clients.Training;

/// <summary>
/// A Træner's ledige tider (#1110), the PT-forløb (#1331) and a member's Samtykke and log of helbredsdata reads (#1327) in
/// Training, reached through the gateway's route <c>api/training</c>, over a typed client. A rejection is a
/// <see cref="ClientResult{T}"/> problem with Training's <c>code</c>; every other failure becomes a
/// <see cref="TrainingUnavailableException"/>.
/// </summary>
/// <param name="http">A client with the gateway's base address and the <see cref="BearerTokenHandler"/>, from <c>IHttpClientFactory</c>.</param>
public sealed class TrainingClient(HttpClient http) : ITrainingClient
{
    private const string AvailableTimesPath = "api/training/available-times";

    private const string ProgramsPath = "api/training/training-programs";

    private const string ConsentsPath = "api/training/consents/mine";

    private const string HealthDataReadsPath = "api/training/health-data-reads/mine";

    // The statuses Training says no with, each with a code (contracts/openapi/trainingservice.json). A 403 has none: the token has no role Træner or Admin
    private static readonly HashSet<HttpStatusCode> RejectionStatuses = [HttpStatusCode.BadRequest, HttpStatusCode.NotFound, HttpStatusCode.Conflict];

    // Writing helbredsdata (#1113) also says no with 403 ConsentNotGiven, when the member gave the Træner no Samtykke
    private static readonly HashSet<HttpStatusCode> HealthDataRejectionStatuses = [.. RejectionStatuses, HttpStatusCode.Forbidden];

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
    public Task<IReadOnlyList<ConsentResponse>> GetMyConsentsAsync(CancellationToken cancellationToken)
    {
        return GetListAsync<ConsentResponse>(ConsentsPath, "samtykker", cancellationToken);
    }

    /// <inheritdoc />
    public async Task<ClientResult<int?>> GiveConsentAsync(Guid trainerId, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Put, new Uri($"{ConsentsPath}/{trainerId}", UriKind.Relative));
        return await SendAsync(message, HttpStatusCode.NoContent, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<ClientResult<int?>> RecordTrainingDataAsync(Guid memberId, Guid sessionId, TrainingData data, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Put, new Uri($"{ProgramsPath}/{memberId}/sessions/{sessionId}/training-data", UriKind.Relative))
        {
            Content = JsonContent.Create(data),
        };
        return await SendAsync(message, HttpStatusCode.NoContent, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<ClientResult<int?>> WithdrawConsentAsync(Guid trainerId, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Delete, new Uri($"{ConsentsPath}/{trainerId}", UriKind.Relative));
        return await SendAsync(message, HttpStatusCode.NoContent, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<HealthDataReadResponse>> GetMyHealthDataReadsAsync(CancellationToken cancellationToken)
    {
        return GetListAsync<HealthDataReadResponse>(HealthDataReadsPath, "læsninger af helbredsdata", cancellationToken);
    }

    /// <inheritdoc />
    public async Task<ClientResult<int?>> RecordHealthDataAsync(Guid memberId, Guid sessionId, HealthData data, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Put, new Uri($"{ProgramsPath}/{memberId}/sessions/{sessionId}/health-data", UriKind.Relative))
        {
            Content = JsonContent.Create(data),
        };
        return await SendAsync(message, HttpStatusCode.NoContent, cancellationToken, HealthDataRejectionStatuses).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<byte[]> GetMyTrainingDataExportAsync(CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await http.GetAsync(new Uri($"{ProgramsPath}/mine/export", UriKind.Relative), cancellationToken).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                throw new TrainingUnavailableException($"Training answered {(int)response.StatusCode}.");
            }

            return await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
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

    // The accepted status is ok; a rejection status, or one the caller adds such as a 403, is a problem with its code. A 503 is a
    // problem only when it carries a code (the Samtykke's MembershipUnavailable); without one it is Training being down.
    // Anything else, a 403 among them, is unavailable
    private async Task<ClientResult<int?>> SendAsync(
        HttpRequestMessage message, HttpStatusCode accepted, CancellationToken cancellationToken, HashSet<HttpStatusCode>? rejections = null)
    {
        try
        {
            using HttpResponseMessage response = await http.SendAsync(message, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == accepted)
            {
                return ClientResult.Ok<int?>(null, response.StatusCode);
            }

            if ((rejections ?? RejectionStatuses).Contains(response.StatusCode) || response.StatusCode == HttpStatusCode.ServiceUnavailable)
            {
                string code = await ProblemDetailsReader.ReadCodeAsync(response, cancellationToken).ConfigureAwait(false);
                if (RejectionStatuses.Contains(response.StatusCode) || code.Length > 0)
                {
                    return ClientResult.Problem<int?>(response.StatusCode, code);
                }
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
