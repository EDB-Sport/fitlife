using System.Security.Claims;
using FitLife.Authentication;
using FitLife.OpenApi;
using MembershipService.Application;
using MembershipService.Domain;
using Microsoft.AspNetCore.Http.HttpResults;

namespace MembershipService.Api;

/// <summary>Cancelling the membership (UC8) and taking the cancellation back (Opsigelse trukket tilbage, #1289).</summary>
public static class MembershipCancellationEndpoints
{
    /// <summary>
    /// Maps <c>POST /members/me/cancellation</c> and <c>DELETE /members/me/cancellation</c> on the members group, which needs a
    /// token with an account id.
    /// </summary>
    /// <param name="members">The <c>/members</c> group.</param>
    /// <returns>The group.</returns>
    public static RouteGroupBuilder MapCancellationEndpoints(this RouteGroupBuilder members)
    {
        ArgumentNullException.ThrowIfNull(members);
        members.MapPost("/me/cancellation", Cancel)
            .WithName("CancelMyMembership")
            .WithSummary("Cancels the membership of the account in the token with one month's notice: it ends after the last day of the next month")
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithMetadata(new ProblemCodesAttribute(StatusCodes.Status409Conflict, nameof(CancelResult.MembershipAlreadyCancelled), nameof(CancelResult.StaffMembershipKept), ConcurrentChangeExceptionHandler.Code));
        members.MapDelete("/me/cancellation", WithdrawCancellation)
            .WithName("WithdrawMyCancellation")
            .WithSummary("Takes back the cancellation of the membership of the account in the token, up to and including the last training day: it is Aktiv again, or Betaling mangler when a fee is owed")
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithMetadata(new ProblemCodesAttribute(
                StatusCodes.Status409Conflict,
                nameof(WithdrawCancellationResult.NoCancellationToWithdraw),
                nameof(WithdrawCancellationResult.LastTrainingDayPassed),
                ConcurrentChangeExceptionHandler.Code));
        return members;
    }

    private static async Task<Results<Ok<MembershipCancellationResponse>, NotFound, ProblemHttpResult>> Cancel(
        ClaimsPrincipal user, CancelMembershipHandler handler, CancellationToken cancellationToken)
    {
        MembershipCommandResult<CancelResult> result = await handler.HandleAsync(
            new CancelMembershipCommand(user.GetAccountId()), cancellationToken).ConfigureAwait(false);
        if (result.Membership is null)
        {
            return TypedResults.NotFound();
        }

        if (result.Result == CancelResult.StaffMembershipKept)
        {
            return MemberEndpoints.Conflict("Staff keep their membership while they hold Træner or Admin", nameof(CancelResult.StaffMembershipKept));
        }

        if (result.Result != CancelResult.Cancelled || result.Membership.LastTrainingDay is not { } lastTrainingDay)
        {
            return MemberEndpoints.Conflict("The membership is already cancelled", nameof(CancelResult.MembershipAlreadyCancelled));
        }

        return TypedResults.Ok(new MembershipCancellationResponse(lastTrainingDay));
    }

    private static async Task<Results<Ok<MyMembershipResponse>, NotFound, ProblemHttpResult>> WithdrawCancellation(
        ClaimsPrincipal user, WithdrawCancellationHandler handler, [AsParameters] MembershipReaders readers, CancellationToken cancellationToken)
    {
        MembershipCommandResult<WithdrawCancellationResult> result = await handler.HandleAsync(
            new WithdrawCancellationCommand(user.GetAccountId()), cancellationToken).ConfigureAwait(false);
        if (result.Membership is null)
        {
            return TypedResults.NotFound();
        }

        switch (result.Result)
        {
            case WithdrawCancellationResult.NoCancellationToWithdraw:
                return MemberEndpoints.Conflict("The membership is not cancelled", nameof(WithdrawCancellationResult.NoCancellationToWithdraw));
            case WithdrawCancellationResult.LastTrainingDayPassed:
                return MemberEndpoints.Conflict("The last training day has passed: the membership has ended", nameof(WithdrawCancellationResult.LastTrainingDayPassed));
            default:
                break;
        }

        // Taken back: the answer is the body of GET /members/me
        MyMembershipResponse? mine = await MemberEndpoints.FindMine(user.GetAccountId(), readers, cancellationToken).ConfigureAwait(false);
        if (mine is null)
        {
            return TypedResults.NotFound();
        }

        return TypedResults.Ok(mine);
    }
}
