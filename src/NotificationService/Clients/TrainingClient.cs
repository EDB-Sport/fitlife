using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace NotificationService.Clients;

/// <summary>
/// Training's list of a personlig træner's PT-forløb (<c>GET training-programs</c>), asked with the trainer's own token, so
/// it answers only that trainer's (#1118). A typed client with the standard resilience handler, as Membership's (#256).
/// Every failure becomes <see cref="TrainersMembers.Unavailable"/>, never an exception.
/// </summary>
/// <param name="http">A client with Training's base address, from <c>IHttpClientFactory</c>.</param>
public sealed class TrainingClient(HttpClient http) : ITrainingClient
{
    /// <summary>The configuration key of Training's address.</summary>
    public const string BaseUrlConfigurationKey = "Training:BaseUrl";

    // A missing or null field is an answer Notification can't read, not a default value: no member Guid.Empty (#607)
    private static readonly JsonSerializerOptions AnswerOptions = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    /// <inheritdoc />
    public async Task<TrainersMembers> ListTrainersMembersAsync(string bearerToken, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("training-programs", UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
        try
        {
            using HttpResponseMessage response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                return TrainersMembers.Unavailable;
            }

            List<TrainingProgramResponse>? programs = await response.Content.ReadFromJsonAsync<List<TrainingProgramResponse>>(AnswerOptions, cancellationToken).ConfigureAwait(false);
            if (programs is null)
            {
                return TrainersMembers.Unavailable;
            }

            return TrainersMembers.Of([.. programs.Select(program => new TrainersMember(program.MemberId, program.Active))]);
        }
        catch (HttpRequestException)
        {
            // No connection to Training
            return TrainersMembers.Unavailable;
        }
        catch (BrokenCircuitException)
        {
            // The circuit is open after too many failures, so Training isn't asked at all
            return TrainersMembers.Unavailable;
        }
        catch (TimeoutRejectedException)
        {
            // The resilience handler's time-out. The caller's own cancellation is passed on
            return TrainersMembers.Unavailable;
        }
        catch (JsonException)
        {
            // An answer we can't read
            return TrainersMembers.Unavailable;
        }
    }

    /// <summary>The fields of a PT-forløb in Training's answer that Notification reads.</summary>
    /// <param name="MemberId">The member.</param>
    /// <param name="Active">Whether the PT-forløb is active (#1115).</param>
    private sealed record TrainingProgramResponse(Guid MemberId, bool Active);
}
