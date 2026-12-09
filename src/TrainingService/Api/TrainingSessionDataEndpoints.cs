using System.Security.Claims;
using FitLife.Authentication;
using FitLife.OpenApi;
using Microsoft.AspNetCore.Http.HttpResults;
using TrainingService.Application;
using TrainingService.Domain;

namespace TrainingService.Api;

/// <summary>
/// After a træningspas the Træner writes its træningsdata and helbredsdata (#1113). The trainer is always the token's account, so
/// no route reaches another trainer's PT-forløb, and helbredsdata need the member's Samtykke to that trainer.
/// </summary>
public static class TrainingSessionDataEndpoints
{
    private const string Tag = "TrainingPrograms";

    private const string SessionRoute = "/training-programs/{memberId:guid}/sessions/{sessionId:guid}";

    /// <summary>
    /// Maps <c>PUT /training-programs/{memberId}/sessions/{sessionId}/training-data</c> and <c>.../health-data</c> for Træner and
    /// Admin (docs/domain/ACCESS.md).
    /// </summary>
    /// <param name="app">The routes.</param>
    /// <returns>The routes.</returns>
    public static IEndpointRouteBuilder MapTrainingSessionDataEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPut($"{SessionRoute}/training-data", RecordTrainingData)
            .RequireAuthorization(FitLifePolicies.TraenerOrAdmin)
            .WithTags(Tag)
            .WithName("RecordTrainingData")
            .WithSummary("The Træner behind the token writes what was trained on a træningspas of their PT-forløb with the member")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithMetadata(new ProblemCodesAttribute(StatusCodes.Status400BadRequest, nameof(TrainingProgramOutcome.TrainingDataInvalid)))
            .WithMetadata(new ProblemCodesAttribute(StatusCodes.Status404NotFound, nameof(TrainingProgramOutcome.ProgramNotFound), nameof(TrainingProgramOutcome.SessionNotFound)))
            .WithMetadata(new ProblemCodesAttribute(StatusCodes.Status409Conflict, nameof(TrainingProgramOutcome.ConcurrentChange)));
        app.MapPut($"{SessionRoute}/health-data", RecordHealthData)
            .RequireAuthorization(FitLifePolicies.TraenerOrAdmin)
            .WithTags(Tag)
            .WithName("RecordHealthData")
            .WithSummary("The Træner behind the token writes the member's helbredsdata on a træningspas; only while the member's Samtykke to them is given")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithMetadata(new ProblemCodesAttribute(StatusCodes.Status400BadRequest, nameof(TrainingProgramOutcome.HealthDataInvalid)))
            .WithMetadata(new ProblemCodesAttribute(StatusCodes.Status403Forbidden, nameof(TrainingProgramOutcome.ConsentNotGiven)))
            .WithMetadata(new ProblemCodesAttribute(StatusCodes.Status404NotFound, nameof(TrainingProgramOutcome.ProgramNotFound), nameof(TrainingProgramOutcome.SessionNotFound)))
            .WithMetadata(new ProblemCodesAttribute(StatusCodes.Status409Conflict, nameof(TrainingProgramOutcome.ConcurrentChange)));
        return app;
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> RecordTrainingData(
        [AsParameters] TrainingSessionAddress session, RecordTrainingDataRequest request, ClaimsPrincipal user, TrainingSessionDataHandler handler, CancellationToken cancellationToken)
    {
        IReadOnlyList<Exercise> exercises = [.. (request.Exercises ?? []).Select(exercise => new Exercise(exercise.Name ?? string.Empty, exercise.Sets, exercise.Repetitions, exercise.Load))];
        if (TrainingData.Of(exercises, request.Notes) is not { } data)
        {
            return Problem(TrainingProgramOutcome.TrainingDataInvalid);
        }

        return Answer(await handler.RecordTrainingDataAsync(Trainer(user), session.MemberId, session.SessionId, data, cancellationToken).ConfigureAwait(false));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> RecordHealthData(
        [AsParameters] TrainingSessionAddress session, RecordHealthDataRequest request, ClaimsPrincipal user, TrainingSessionDataHandler handler, CancellationToken cancellationToken)
    {
        if (HealthData.Of(request.Pulse, request.Weight) is not { } data)
        {
            return Problem(TrainingProgramOutcome.HealthDataInvalid);
        }

        return Answer(await handler.RecordHealthDataAsync(Trainer(user), session.MemberId, session.SessionId, data, cancellationToken).ConfigureAwait(false));
    }

    private static Results<NoContent, ProblemHttpResult> Answer(TrainingProgramOutcome outcome)
    {
        if (outcome == TrainingProgramOutcome.Done)
        {
            return TypedResults.NoContent();
        }

        return Problem(outcome);
    }

    // The trainer is the token's account. A staff token always has one; an unreadable id matches no PT-forløb
    private static Guid Trainer(ClaimsPrincipal user)
    {
        if (Guid.TryParse(user.GetAccountId(), out Guid trainerId))
        {
            return trainerId;
        }

        return Guid.Empty;
    }

    private static ProblemHttpResult Problem(TrainingProgramOutcome outcome)
    {
        (int status, string title) = outcome switch
        {
            TrainingProgramOutcome.TrainingDataInvalid => (StatusCodes.Status400BadRequest, "Give each exercise a name, at least one set and repetition and no negative load, or write a note."),
            TrainingProgramOutcome.HealthDataInvalid => (StatusCodes.Status400BadRequest, "Give a pulse or a weight above 0."),
            TrainingProgramOutcome.ConsentNotGiven => (StatusCodes.Status403Forbidden, "The member has not given you their Samtykke to helbredsdata."),
            TrainingProgramOutcome.ProgramNotFound => (StatusCodes.Status404NotFound, "You have no PT-forløb with the member."),
            TrainingProgramOutcome.SessionNotFound => (StatusCodes.Status404NotFound, "The PT-forløb has no such træningspas."),
            _ => (StatusCodes.Status409Conflict, "The PT-forløb changed at the same time. Try again."),
        };
        return TrainingProblems.Typed(status, title, outcome.ToString());
    }
}
