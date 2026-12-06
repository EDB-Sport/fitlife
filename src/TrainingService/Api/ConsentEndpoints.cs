using System.Security.Claims;
using FitLife.Authentication;
using FitLife.OpenApi;
using Microsoft.AspNetCore.Http.HttpResults;
using TrainingService.Application;
using TrainingService.Domain;

namespace TrainingService.Api;

/// <summary>
/// A member's Samtykke to share their helbredsdata with one personlig træner, and the log of who read them (#1112). The
/// member's routes have no member id: the member is the one behind the token's account.
/// </summary>
public static class ConsentEndpoints
{
    private const string Tag = "Consents";

    /// <summary>
    /// Maps <c>GET /consents/mine</c>, <c>PUT</c> and <c>DELETE /consents/mine/{trainerId}</c> and <c>GET /health-data-reads/mine</c>
    /// for Medlem, and <c>GET /members/{memberId}/health-data</c> for staff, which answers only the trainer with the
    /// member's Samtykke (docs/domain/ACCESS.md).
    /// </summary>
    /// <param name="app">The routes.</param>
    /// <returns>The routes.</returns>
    public static IEndpointRouteBuilder MapConsentEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/consents/mine", List)
            .RequireAuthorization(FitLifePolicies.Medlem)
            .WithTags(Tag)
            .WithName("ListMyConsents")
            .WithSummary("The Samtykke the member behind the token has given now, the oldest first")
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithMetadata(new ProblemCodesAttribute(StatusCodes.Status503ServiceUnavailable, nameof(ConsentOutcome.MembershipUnavailable)));
        app.MapPut("/consents/mine/{trainerId:guid}", Give)
            .RequireAuthorization(FitLifePolicies.Medlem)
            .WithTags(Tag)
            .WithName("GiveConsent")
            .WithSummary("The member behind the token gives their Samtykke to share helbredsdata with this trainer; giving it again changes nothing")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithMetadata(new ProblemCodesAttribute(StatusCodes.Status404NotFound, nameof(ConsentOutcome.NotAMember)))
            .WithMetadata(new ProblemCodesAttribute(StatusCodes.Status409Conflict, TrainingProblems.ConcurrentChange))
            .WithMetadata(new ProblemCodesAttribute(StatusCodes.Status503ServiceUnavailable, nameof(ConsentOutcome.MembershipUnavailable)));
        app.MapDelete("/consents/mine/{trainerId:guid}", Withdraw)
            .RequireAuthorization(FitLifePolicies.Medlem)
            .WithTags(Tag)
            .WithName("WithdrawConsent")
            .WithSummary("The member behind the token withdraws their Samtykke to this trainer, who reads no helbredsdata from then on")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithMetadata(new ProblemCodesAttribute(StatusCodes.Status404NotFound, nameof(ConsentOutcome.ConsentNotGiven), nameof(ConsentOutcome.NotAMember)))
            .WithMetadata(new ProblemCodesAttribute(StatusCodes.Status409Conflict, TrainingProblems.ConcurrentChange))
            .WithMetadata(new ProblemCodesAttribute(StatusCodes.Status503ServiceUnavailable, nameof(ConsentOutcome.MembershipUnavailable)));
        return app.MapHealthDataEndpoints();
    }

    // The log of who read the member's helbredsdata, and the trainer's read that it logs
    private static IEndpointRouteBuilder MapHealthDataEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/health-data-reads/mine", ListReads)
            .RequireAuthorization(FitLifePolicies.Medlem)
            .WithTags(Tag)
            .WithName("ListMyHealthDataReads")
            .WithSummary("Who read the helbredsdata of the member behind the token, and when, the newest first")
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithMetadata(new ProblemCodesAttribute(StatusCodes.Status503ServiceUnavailable, nameof(ConsentOutcome.MembershipUnavailable)));
        app.MapGet("/members/{memberId:guid}/health-data", ReadHealthData)
            .RequireAuthorization(FitLifePolicies.TraenerOrAdmin)
            .WithTags(Tag)
            .WithName("ReadHealthData")
            .WithSummary("A member's helbredsdata, only for the trainer the member gave their Samtykke; every read is logged for the member")
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithMetadata(new ProblemCodesAttribute(StatusCodes.Status403Forbidden, nameof(ConsentOutcome.ConsentNotGiven)));
        return app;
    }

    private static async Task<Results<Ok<IReadOnlyList<ConsentResponse>>, ProblemHttpResult>> List(
        ClaimsPrincipal user, HttpContext http, MyConsentsHandler handler, CancellationToken cancellationToken)
    {
        if (Account(user, http) is not { } account)
        {
            return TypedResults.Ok<IReadOnlyList<ConsentResponse>>([]);
        }

        MemberList<Consent> given = await handler.ListAsync(account, cancellationToken).ConfigureAwait(false);
        if (given.IsMembershipUnavailable)
        {
            return Problem(ConsentOutcome.MembershipUnavailable);
        }

        return TypedResults.Ok<IReadOnlyList<ConsentResponse>>([.. given.Items.Select(consent => new ConsentResponse(consent.TrainerId, consent.GivenAt))]);
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> Give(
        Guid trainerId, ClaimsPrincipal user, HttpContext http, MyConsentsHandler handler, CancellationToken cancellationToken)
    {
        if (Account(user, http) is not { } account)
        {
            return Problem(ConsentOutcome.NotAMember);
        }

        return Answer(await handler.GiveAsync(account, trainerId, cancellationToken).ConfigureAwait(false));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> Withdraw(
        Guid trainerId, ClaimsPrincipal user, HttpContext http, MyConsentsHandler handler, CancellationToken cancellationToken)
    {
        if (Account(user, http) is not { } account)
        {
            return Problem(ConsentOutcome.NotAMember);
        }

        return Answer(await handler.WithdrawAsync(account, trainerId, cancellationToken).ConfigureAwait(false));
    }

    private static async Task<Results<Ok<IReadOnlyList<HealthDataReadResponse>>, ProblemHttpResult>> ListReads(
        ClaimsPrincipal user, HttpContext http, MyConsentsHandler handler, CancellationToken cancellationToken)
    {
        if (Account(user, http) is not { } account)
        {
            return TypedResults.Ok<IReadOnlyList<HealthDataReadResponse>>([]);
        }

        MemberList<HealthDataRead> reads = await handler.ListReadsAsync(account, cancellationToken).ConfigureAwait(false);
        if (reads.IsMembershipUnavailable)
        {
            return Problem(ConsentOutcome.MembershipUnavailable);
        }

        return TypedResults.Ok<IReadOnlyList<HealthDataReadResponse>>([.. reads.Items.Select(read => new HealthDataReadResponse(read.ReadBy, read.ReadAt))]);
    }

    private static async Task<Results<Ok<HealthDataResponse>, ProblemHttpResult>> ReadHealthData(
        Guid memberId, ClaimsPrincipal user, ReadHealthDataHandler handler, CancellationToken cancellationToken)
    {
        HealthDataRead? read = null;
        if (Guid.TryParse(user.GetAccountId(), out Guid readerAccountId))
        {
            read = await handler.ReadAsync(memberId, readerAccountId, cancellationToken).ConfigureAwait(false);
        }

        if (read is null)
        {
            // No helbredsdata without the member's Samtykke to this account, and nothing is logged
            return TypedResults.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "The member has given you no Samtykke to read their helbredsdata.",
                extensions: new Dictionary<string, object?>(StringComparer.Ordinal) { ["code"] = nameof(ConsentOutcome.ConsentNotGiven) });
        }

        return TypedResults.Ok(new HealthDataResponse(read.MemberId, read.ReadAt));
    }

    // The token's account, or null for a token without an account id, which belongs to no member
    private static MemberAccount? Account(ClaimsPrincipal user, HttpContext http)
    {
        if (!Guid.TryParse(user.GetAccountId(), out Guid accountId))
        {
            return null;
        }

        return new MemberAccount(accountId, http.Request.Headers.Authorization.ToString()["Bearer ".Length..]);
    }

    private static Results<NoContent, ProblemHttpResult> Answer(ConsentOutcome outcome)
    {
        if (outcome == ConsentOutcome.Done)
        {
            return TypedResults.NoContent();
        }

        return Problem(outcome);
    }

    private static ProblemHttpResult Problem(ConsentOutcome outcome)
    {
        (int status, string title) = outcome switch
        {
            ConsentOutcome.ConsentNotGiven => (StatusCodes.Status404NotFound, "The member has given no Samtykke to this trainer."),
            ConsentOutcome.NotAMember => (StatusCodes.Status404NotFound, "The account is not a member."),
            _ => (StatusCodes.Status503ServiceUnavailable, "Membership didn't answer. Try again."),
        };
        return TypedResults.Problem(
            statusCode: status,
            title: title,
            extensions: new Dictionary<string, object?>(StringComparer.Ordinal) { ["code"] = outcome.ToString() });
    }
}
