using System.Security.Claims;
using FitLife.Authentication;
using FitLife.OpenApi;
using MembershipService.Application;
using MembershipService.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Http.Metadata;

namespace MembershipService.Api;

/// <summary>Joining FitLife, and the lookup by account id other services use (CONTEXT-MAP section 4, Open Host Service).</summary>
public static class MemberEndpoints
{
    // Membership's 409 on joining; not a result name, because a join that finds a member returns no result (#785)
    private const string AccountIsAlreadyAMember = "AccountIsAlreadyAMember";

    // Joining works without a body. Without this, a request with no content type matches the 404 fallback instead of the route
    private static readonly AcceptsMetadata AnyContentType = new([], typeof(JoinRequest), isOptional: true);

    // Every PauseResult but Paused, and a lost concurrent save
    private static readonly string[] PauseCodes =
    [
        nameof(PauseResult.MembershipNotActive),
        nameof(PauseResult.PauseStartsInThePast),
        nameof(PauseResult.PauseEndsBeforeItStarts),
        nameof(PauseResult.PauseStartsThisMonth),
        nameof(PauseResult.PauseStartsInsideAMonth),
        nameof(PauseResult.PauseEndsInsideAMonth),
        ConcurrentChangeExceptionHandler.Code,
    ];

    /// <summary>
    /// Maps <c>POST /members</c>, <c>GET /members/me</c>, <c>POST /members/me/payment</c>, <c>GET /members/by-account/{accountId}</c>,
    /// <c>PUT</c> and <c>DELETE /members/me/pause</c>, and <c>POST /members/me/cancellation</c>. All need a token from Identity, except
    /// <c>GET /members/first-fee</c>, which <c>/bliv-medlem</c> reads before the person has an account (#1294). A status is the status on today, the UTC date.
    /// </summary>
    /// <param name="app">The routes.</param>
    /// <returns>The routes.</returns>
    public static IEndpointRouteBuilder MapMemberEndpoints(this IEndpointRouteBuilder app)
    {
        // Every route needs a token, so the group documents the 401, which has no body (#784)
        RouteGroupBuilder members = app.MapGroup("/members").RequireAuthorization().WithTags("Members")
            .WithMetadata(new ProducesResponseTypeMetadata(StatusCodes.Status401Unauthorized, typeof(void)))
            .AddEndpointFilter(RequireAccountId);
        members.MapPost("/", Join)
            .WithName("JoinMembership")
            .WithSummary("The account in the token joins FitLife and gets an active membership")
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithMetadata(AnyContentType, new ProblemCodesAttribute(StatusCodes.Status409Conflict, AccountIsAlreadyAMember));
        members.MapGet("/by-account/{accountId}", GetByAccount)
            .WithName("GetMemberByAccount")
            .WithSummary("The member id of an account, and whether its membership is active. For a Træner's or Admin's own account it gives them the Personalemedlemskab first, once (#1140)");
        members.MapGet("/me", GetMine)
            .WithName("GetMyMembership")
            .WithSummary("The membership of the account in the token: type, status and start date. For a Træner or Admin it gives them the Personalemedlemskab first, once (#1140)");
        members.MapPost("/me/payment", Pay)
            .WithName("PayMembership")
            .WithSummary("The account in the token pays a missing fee: Betaling mangler becomes Aktiv, a cancelled membership stays cancelled")
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithMetadata(new ProblemCodesAttribute(StatusCodes.Status409Conflict, nameof(PayMembershipResult.NothingIsOwed), nameof(PayMembershipResult.ChargeDeclined), nameof(PayMembershipResult.PaymentInProgress), ConcurrentChangeExceptionHandler.Code));
        members.MapPut("/me/pause", Pause)
            .WithName("PauseMyMembership")
            .WithSummary("Pauses the membership of the account in the token for whole calendar months, from the 1st of next month at the earliest: from the 1st of a month to the last day of a month, both included")
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithMetadata(new ProblemCodesAttribute(StatusCodes.Status409Conflict, PauseCodes));
        members.MapDelete("/me/pause", EndPause)
            .WithName("EndMyPause")
            .WithSummary("Ends the pause of the membership of the account in the token: it is active from today")
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithMetadata(new ProblemCodesAttribute(StatusCodes.Status409Conflict, nameof(EndPauseResult.NoPauseToEnd), ConcurrentChangeExceptionHandler.Code));
        members.MapPost("/me/cancellation", Cancel)
            .WithName("CancelMyMembership")
            .WithSummary("Cancels the membership of the account in the token with one month's notice: it ends after the last day of the next month")
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithMetadata(new ProblemCodesAttribute(StatusCodes.Status409Conflict, nameof(CancelResult.MembershipAlreadyCancelled), nameof(CancelResult.StaffMembershipKept), ConcurrentChangeExceptionHandler.Code));
        return MapFirstFee(app);
    }

    // Every route here, and the choice in MemberNameEndpoints, reads the account id. A valid token without one (no `sub`) is answered 401, as before #368,
    // so GetAccountId() never throws in a route
    internal static async ValueTask<object?> RequireAccountId(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        if (string.IsNullOrWhiteSpace(context.HttpContext.User.FindFirstValue(FitLifeJwt.AccountIdClaim)))
        {
            return TypedResults.Unauthorized();
        }

        return await next(context).ConfigureAwait(false);
    }

    // Outside the group: open, and read before there is an account id (#1294)
    private static IEndpointRouteBuilder MapFirstFee(IEndpointRouteBuilder app)
    {
        app.MapGet("/members/first-fee", GetFirstFee)
            .AllowAnonymous()
            .WithTags("Members")
            .WithName("GetFirstFee")
            .WithSummary("What the first fee at Indmeldelse costs today, pro rata for the days left of the month, and the monthly fee after it");
        return app;
    }

    private static Ok<FirstFeeResponse> GetFirstFee(MembershipFee fee, TimeProvider clock)
    {
        // Today as the join sees it: the UTC date
        return TypedResults.Ok(new FirstFeeResponse(fee.FirstFeeOn(MembershipLookup.Today(clock)), fee.MonthlyFeeDkk));
    }

    private static async Task<Results<Created<MemberResponse>, ProblemHttpResult, ValidationProblem>> Join(
        JoinRequest? request, ClaimsPrincipal user, JoinMembershipHandler handler, TimeProvider clock, CancellationToken cancellationToken)
    {
        string? name = request?.Name;
        if (name?.Length > Member.NameMaxLength)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                ["name"] = [$"The name may have at most {Member.NameMaxLength} characters."],
            });
        }

        string accountId = user.GetAccountId();
        JoinResult result = await handler.HandleAsync(new JoinMembershipCommand(accountId, name, IsStaff(user)), cancellationToken).ConfigureAwait(false);
        if (result.Member is null || result.Membership is null)
        {
            return Conflict("The account is already a member", AccountIsAlreadyAMember);
        }

        DateOnly today = MembershipLookup.Today(clock);
        MemberResponse response = Lookup(result.Member, result.Membership, today);
        return TypedResults.Created(new Uri($"/members/by-account/{Uri.EscapeDataString(accountId)}", UriKind.Relative), response);
    }

    private static async Task<Results<Ok<MyMembershipResponse>, NotFound>> GetMine(
        ClaimsPrincipal user, [AsParameters] MembershipReaders readers, [AsParameters] StaffRoleFollowers staffRole, CancellationToken cancellationToken)
    {
        await FollowTheStaffRoleAsync(user, staffRole, cancellationToken).ConfigureAwait(false);
        // The account comes from the token, never from the path, so a member only ever sees their own (ADR 007)
        MyMembershipResponse? mine = await FindMine(user.GetAccountId(), readers, cancellationToken).ConfigureAwait(false);
        if (mine is null)
        {
            return TypedResults.NotFound();
        }

        return TypedResults.Ok(mine);
    }

    private static async Task<Results<Ok<MyMembershipResponse>, NotFound, ProblemHttpResult>> Pay(
        ClaimsPrincipal user, PayMembershipHandler handler, [AsParameters] MembershipReaders readers, CancellationToken cancellationToken)
    {
        string accountId = user.GetAccountId();
        PayMembershipResult result = await handler.HandleAsync(new PayMembershipCommand(accountId), cancellationToken).ConfigureAwait(false);
        switch (result)
        {
            case PayMembershipResult.NotAMember:
                return TypedResults.NotFound();
            case PayMembershipResult.NothingIsOwed:
                return Conflict("The membership owes no fee", nameof(PayMembershipResult.NothingIsOwed));
            case PayMembershipResult.ChargeDeclined:
                return Conflict("The payment provider did not accept the charge", nameof(PayMembershipResult.ChargeDeclined));
            case PayMembershipResult.PaymentInProgress:
                return Conflict("Another payment of the fee is in progress", nameof(PayMembershipResult.PaymentInProgress));
            default:
                break;
        }

        // Paid: the answer is the body of GET /members/me
        MyMembershipResponse? mine = await FindMine(accountId, readers, cancellationToken).ConfigureAwait(false);
        if (mine is null)
        {
            return TypedResults.NotFound();
        }

        return TypedResults.Ok(mine);
    }

    private static async Task<Results<Ok<MyMembershipResponse>, NotFound, ProblemHttpResult, ValidationProblem>> Pause(
        PauseRequest request, ClaimsPrincipal user, PauseMembershipHandler handler, [AsParameters] MembershipReaders readers, CancellationToken cancellationToken)
    {
        // A malformed date never reaches here: the body doesn't bind, which is a 400. A missing one is a 400 too
        if (request.From is not { } from || request.To is not { } to)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                ["from"] = ["Both from and to are needed, as dates like 2026-12-01."],
                ["to"] = ["Both from and to are needed, as dates like 2026-12-01."],
            });
        }

        MembershipCommandResult<PauseResult> result = await handler.HandleAsync(
            new PauseMembershipCommand(user.GetAccountId(), from, to), cancellationToken).ConfigureAwait(false);
        if (result.Membership is null)
        {
            return TypedResults.NotFound();
        }

        if (result.Result != PauseResult.Paused)
        {
            return Conflict("The membership can't be paused for that period", result.Result.ToString());
        }

        MyMembershipResponse? mine = await FindMine(user.GetAccountId(), readers, cancellationToken).ConfigureAwait(false);
        if (mine is null)
        {
            return TypedResults.NotFound();
        }

        return TypedResults.Ok(mine);
    }

    private static async Task<Results<Ok<MyMembershipResponse>, NotFound, ProblemHttpResult>> EndPause(
        ClaimsPrincipal user, EndPauseHandler handler, [AsParameters] MembershipReaders readers, CancellationToken cancellationToken)
    {
        MembershipCommandResult<EndPauseResult> result = await handler.HandleAsync(
            new EndPauseCommand(user.GetAccountId()), cancellationToken).ConfigureAwait(false);
        if (result.Membership is null)
        {
            return TypedResults.NotFound();
        }

        if (result.Result != EndPauseResult.PauseEnded)
        {
            return Conflict("The membership has no pause to end", result.Result.ToString());
        }

        MyMembershipResponse? mine = await FindMine(user.GetAccountId(), readers, cancellationToken).ConfigureAwait(false);
        if (mine is null)
        {
            return TypedResults.NotFound();
        }

        return TypedResults.Ok(mine);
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
            return Conflict("Staff keep their membership while they hold Træner or Admin", nameof(CancelResult.StaffMembershipKept));
        }

        if (result.Result != CancelResult.Cancelled || result.Membership.LastTrainingDay is not { } lastTrainingDay)
        {
            return Conflict("The membership is already cancelled", nameof(CancelResult.MembershipAlreadyCancelled));
        }

        return TypedResults.Ok(new MembershipCancellationResponse(lastTrainingDay));
    }

    // 409 problem details whose extension "code" names what was rejected, e.g. "PauseStartsInThePast"
    private static ProblemHttpResult Conflict(string title, string code)
    {
        return TypedResults.Problem(
            title: title,
            statusCode: StatusCodes.Status409Conflict,
            extensions: new Dictionary<string, object?>(StringComparer.Ordinal) { ["code"] = code });
    }

    // The body of GET /members/me, and of the pay and pause endpoints. Like the lookup by account, it names the pause period
    // only while it is running or still to come (#676)
    private static MyMembershipResponse Mine(Member member, Membership membership, DateOnly today)
    {
        bool pauseNotOver = membership.HasPauseNotOverOn(today);
        return new MyMembershipResponse(
            membership.MemberId,
            membership.Type,
            membership.StatusOn(today),
            membership.MayBookOn(today), // Opsagt may still book (#913)
            membership.StartDate,
            pauseNotOver ? membership.PausedFrom : null,
            pauseNotOver ? membership.PausedTo : null,
            membership.LastTrainingDay,
            membership.OwesFee,
            membership.PaymentDeadline,
            member.ShowsFirstName);
    }

    private static async Task<MyMembershipResponse?> FindMine(string accountId, MembershipReaders readers, CancellationToken cancellationToken)
    {
        Member? member = await readers.Members.FindByAccountIdAsync(accountId, cancellationToken).ConfigureAwait(false);
        if (member is null)
        {
            return null;
        }

        Membership? membership = await readers.Memberships.FindByMemberIdAsync(member.Id, cancellationToken).ConfigureAwait(false);
        if (membership is null)
        {
            return null;
        }

        DateOnly today = MembershipLookup.Today(readers.Clock);
        return Mine(member, membership, today);
    }

    private static async Task<Results<Ok<MemberResponse>, NotFound>> GetByAccount(
        string accountId, ClaimsPrincipal user, [AsParameters] MembershipReaders readers, [AsParameters] StaffRoleFollowers staffRole, CancellationToken cancellationToken)
    {
        // A member looks up only their own account. Another account answers as if it were unknown, so the lookup doesn't tell
        // which accounts are members (review on #199). Staff look up any account: the notification log maps the member they
        // choose to the member id Notification knows (#894)
        bool staff = IsStaff(user);
        bool own = string.Equals(user.GetAccountId(), accountId, StringComparison.Ordinal);
        if (!staff && !own)
        {
            return TypedResults.NotFound();
        }

        if (own)
        {
            // Booking asks with the member's own token: staff reserve on their free membership (#1140), and former staff no longer
            // do (#1162)
            await FollowTheStaffRoleAsync(user, staffRole, cancellationToken).ConfigureAwait(false);
        }

        Member? member = await readers.Members.FindByAccountIdAsync(accountId, cancellationToken).ConfigureAwait(false);
        if (member is null)
        {
            return TypedResults.NotFound();
        }

        Membership? membership = await readers.Memberships.FindByMemberIdAsync(member.Id, cancellationToken).ConfigureAwait(false);
        if (membership is null)
        {
            return TypedResults.NotFound();
        }

        DateOnly today = MembershipLookup.Today(readers.Clock);
        return TypedResults.Ok(Lookup(member, membership, today));
    }

    private static bool IsStaff(ClaimsPrincipal user)
    {
        return user.IsInRole(FitLifeRoles.Traener) || user.IsInRole(FitLifeRoles.Admin);
    }

    // Staff are always members, free of charge (#1140): the first time a Træner or Admin looks up their own membership, they get
    // a Personalemedlemskab, so they never have to join through Bliv medlem. An account that is a member already keeps its own.
    // An account whose token holds neither role any more loses the Personalemedlemskab that day (#1162). Only ever with the
    // account's own token: staff looking up another account change nothing
    private static async Task FollowTheStaffRoleAsync(ClaimsPrincipal user, StaffRoleFollowers staffRole, CancellationToken cancellationToken)
    {
        if (IsStaff(user))
        {
            await staffRole.Join.HandleAsync(new JoinMembershipCommand(user.GetAccountId(), IsStaff: true), cancellationToken).ConfigureAwait(false);
            return;
        }

        await staffRole.EndStaffMembership.HandleAsync(user.GetAccountId(), cancellationToken).ConfigureAwait(false);
    }

    // The pause period is named while it is running or still to come, so Booking can refuse a class session inside it (#536)
    private static MemberResponse Lookup(Member member, Membership membership, DateOnly today)
    {
        bool pauseNotOver = membership.HasPauseNotOverOn(today);
        return new MemberResponse(
            member.Id,
            membership.StatusOn(today),
            membership.MayBookOn(today), // Opsagt may still book (#913)
            pauseNotOver ? membership.PausedFrom : null,
            pauseNotOver ? membership.PausedTo : null);
    }
}
