using System.Security.Claims;
using FitLife.Authentication;
using FitLife.OpenApi;
using Microsoft.AspNetCore.Http.HttpResults;
using TrainingService.Application;
using TrainingService.Domain;

namespace TrainingService.Api;

/// <summary>
/// PT-forløb (#1331): a Træner starts one with a member, adds its træningspas and lists their own; a member lists theirs. The
/// trainer is always the token's account, so no route reaches another trainer's PT-forløb.
/// </summary>
public static class TrainingProgramEndpoints
{
    private const string Tag = "TrainingPrograms";

    /// <summary>
    /// Maps <c>POST</c> and <c>GET /training-programs</c> and <c>POST /training-programs/{memberId}/sessions</c> for Træner and
    /// Admin, and <c>GET /training-programs/mine</c> and <c>GET /training-programs/mine/export</c> for Medlem (docs/domain/ACCESS.md).
    /// </summary>
    /// <param name="app">The routes.</param>
    /// <returns>The routes.</returns>
    public static IEndpointRouteBuilder MapTrainingProgramEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/training-programs", Start)
            .RequireAuthorization(FitLifePolicies.TraenerOrAdmin)
            .WithTags(Tag)
            .WithName("StartTrainingProgram")
            .WithSummary("The Træner behind the token starts a PT-forløb with the member; one per member and trainer")
            .Produces<TrainingProgramResponse>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithMetadata(new ProblemCodesAttribute(StatusCodes.Status400BadRequest, nameof(TrainingProgramOutcome.MemberIdMissing)))
            .WithMetadata(new ProblemCodesAttribute(StatusCodes.Status409Conflict, nameof(TrainingProgramOutcome.ProgramAlreadyStarted)));
        app.MapGet("/training-programs", ListForTrainer)
            .RequireAuthorization(FitLifePolicies.TraenerOrAdmin)
            .WithTags(Tag)
            .WithName("ListTrainersTrainingPrograms")
            .WithSummary("The PT-forløb of the Træner behind the token, the first started first, each active or former")
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);
        app.MapPost("/training-programs/{memberId:guid}/sessions", AddSession)
            .RequireAuthorization(FitLifePolicies.TraenerOrAdmin)
            .WithTags(Tag)
            .WithName("AddTrainingSession")
            .WithSummary("The Træner behind the token adds a træningspas to their PT-forløb with the member")
            .Produces<TrainingSessionResponse>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithMetadata(new ProblemCodesAttribute(StatusCodes.Status400BadRequest, nameof(TrainingProgramOutcome.SessionStartMissing)))
            .WithMetadata(new ProblemCodesAttribute(StatusCodes.Status404NotFound, nameof(TrainingProgramOutcome.ProgramNotFound)))
            .WithMetadata(new ProblemCodesAttribute(StatusCodes.Status409Conflict, nameof(TrainingProgramOutcome.ConcurrentChange)));
        return app.MapMemberEndpoints();
    }

    // The member's own PT-forløb
    private static IEndpointRouteBuilder MapMemberEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/training-programs/mine", ListMine)
            .RequireAuthorization(FitLifePolicies.Medlem)
            .WithTags(Tag)
            .WithName("ListMyTrainingPrograms")
            .WithSummary("The PT-forløb of the member behind the token, with their træningspas and its træningsdata and helbredsdata")
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithMetadata(new ProblemCodesAttribute(StatusCodes.Status503ServiceUnavailable, nameof(ConsentOutcome.MembershipUnavailable)));
        app.MapGet("/training-programs/mine/export", ExportMine)
            .RequireAuthorization(FitLifePolicies.Medlem)
            .WithTags(Tag)
            .WithName("ExportMyTrainingData")
            .WithSummary("All the træningsdata and helbredsdata of the member behind the token, as a JSON file; logged as a read of their helbredsdata")
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithMetadata(new ProblemCodesAttribute(StatusCodes.Status404NotFound, nameof(ConsentOutcome.NotAMember)))
            .WithMetadata(new ProblemCodesAttribute(StatusCodes.Status503ServiceUnavailable, nameof(ConsentOutcome.MembershipUnavailable)));
        return app;
    }

    private static async Task<Results<Created<TrainingProgramResponse>, ProblemHttpResult>> Start(
        StartTrainingProgramRequest request, ClaimsPrincipal user, TrainingProgramsHandler handler, TimeProvider time, CancellationToken cancellationToken)
    {
        (TrainingProgramOutcome outcome, TrainingProgram? program) = await handler.StartAsync(Trainer(user), request.MemberId, cancellationToken).ConfigureAwait(false);
        if (program is null)
        {
            return Problem(outcome);
        }

        return TypedResults.Created($"/training-programs/{program.MemberId}", TrainingProgramResponse.Of(program, time.GetUtcNow()));
    }

    private static async Task<Ok<IReadOnlyList<TrainingProgramResponse>>> ListForTrainer(
        ClaimsPrincipal user, TrainingProgramsHandler handler, TimeProvider time, CancellationToken cancellationToken)
    {
        DateTimeOffset now = time.GetUtcNow();
        IReadOnlyList<TrainingProgram> programs = await handler.ListForTrainerAsync(Trainer(user), cancellationToken).ConfigureAwait(false);
        return TypedResults.Ok<IReadOnlyList<TrainingProgramResponse>>([.. programs.Select(program => TrainingProgramResponse.Of(program, now))]);
    }

    private static async Task<Results<Created<TrainingSessionResponse>, ProblemHttpResult>> AddSession(
        Guid memberId, AddTrainingSessionRequest request, ClaimsPrincipal user, TrainingProgramsHandler handler, CancellationToken cancellationToken)
    {
        if (request.Start is not { } start)
        {
            return Problem(TrainingProgramOutcome.SessionStartMissing);
        }

        (TrainingProgramOutcome outcome, TrainingSession? session) = await handler.AddSessionAsync(Trainer(user), memberId, start, cancellationToken).ConfigureAwait(false);
        if (session is null)
        {
            return Problem(outcome);
        }

        return TypedResults.Created($"/training-programs/{memberId}/sessions/{session.Id}", TrainingSessionResponse.Of(session));
    }

    private static async Task<Results<Ok<IReadOnlyList<TrainingProgramResponse>>, ProblemHttpResult>> ListMine(
        ClaimsPrincipal user, HttpContext http, TrainingProgramsHandler handler, TimeProvider time, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(user.GetAccountId(), out Guid accountId))
        {
            return TypedResults.Ok<IReadOnlyList<TrainingProgramResponse>>([]);
        }

        var account = new MemberAccount(accountId, BearerToken(http));
        MemberList<TrainingProgram> mine = await handler.ListMineAsync(account, cancellationToken).ConfigureAwait(false);
        if (mine.IsMembershipUnavailable)
        {
            return MemberProblem(ConsentOutcome.MembershipUnavailable);
        }

        return TypedResults.Ok<IReadOnlyList<TrainingProgramResponse>>([.. mine.Items.Select(program => TrainingProgramResponse.ForMember(program, time.GetUtcNow()))]);
    }

    // A file to keep: the browser saves it under this name instead of showing it
    private static async Task<Results<Ok<TrainingDataExportResponse>, ProblemHttpResult>> ExportMine(
        ClaimsPrincipal user, HttpContext http, TrainingProgramsHandler handler, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(user.GetAccountId(), out Guid accountId))
        {
            return MemberProblem(ConsentOutcome.NotAMember);
        }

        (ConsentOutcome outcome, TrainingDataExport? export) = await handler.ExportMineAsync(new MemberAccount(accountId, BearerToken(http)), cancellationToken)
            .ConfigureAwait(false);
        if (export is null)
        {
            return MemberProblem(outcome);
        }

        http.Response.Headers.ContentDisposition = "attachment; filename=\"fitlife-traeningsdata.json\"";
        return TypedResults.Ok(new TrainingDataExportResponse(export.MemberId, export.ExportedAt, [.. export.Programs.Select(program => TrainingProgramResponse.ForMember(program, export.ExportedAt))]));
    }

    // The member's token, without the Bearer prefix, which Membership gets unchanged
    private static string BearerToken(HttpContext http)
    {
        return http.Request.Headers.Authorization.ToString()["Bearer ".Length..];
    }

    private static ProblemHttpResult MemberProblem(ConsentOutcome outcome)
    {
        (int status, string title) = outcome switch
        {
            ConsentOutcome.NotAMember => (StatusCodes.Status404NotFound, "The account is not a member."),
            _ => (StatusCodes.Status503ServiceUnavailable, "Membership didn't answer. Try again."),
        };
        return TrainingProblems.Typed(status, title, outcome.ToString());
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
            TrainingProgramOutcome.MemberIdMissing => (StatusCodes.Status400BadRequest, "Name the member."),
            TrainingProgramOutcome.SessionStartMissing => (StatusCodes.Status400BadRequest, "Give the træningspas a start."),
            TrainingProgramOutcome.ProgramAlreadyStarted => (StatusCodes.Status409Conflict, "You have already started a PT-forløb with the member."),
            TrainingProgramOutcome.ProgramNotFound => (StatusCodes.Status404NotFound, "You have no PT-forløb with the member."),
            _ => (StatusCodes.Status409Conflict, "The PT-forløb changed at the same time. Try again."),
        };
        return TrainingProblems.Typed(status, title, outcome.ToString());
    }
}
