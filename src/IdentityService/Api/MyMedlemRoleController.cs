using System.Diagnostics;
using FitLife.Authentication;
using FitLife.OpenApi;
using IdentityService.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace IdentityService.Api;

/// <summary>
/// The account in the token gives itself the role Medlem after joining (#1101), so an Admin or a Træner who joins becomes a
/// member. Any logged-in account may call it; <see cref="GiveMedlemHandler"/> first asks Membership whether it has a membership.
/// </summary>
[ApiController]
[Route("accounts/me/roles/medlem")]
[Authorize]
public sealed class MyMedlemRoleController : ControllerBase
{
    private const string BearerPrefix = "Bearer ";

    private readonly GiveMedlemHandler _handler;

    /// <summary>Creates the controller.</summary>
    /// <param name="handler">Gives the role Medlem.</param>
    public MyMedlemRoleController(GiveMedlemHandler handler)
    {
        _handler = handler;
    }

    /// <summary>
    /// Gives the account in the token the role Medlem, when Membership has a membership for it, and answers a fresh token with
    /// the account's roles. Membership is asked with the caller's own token.
    /// </summary>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <response code="200">The account has the role Medlem, also when it had it already; the fresh token, valid for 60 minutes.</response>
    /// <response code="404">No account has the token's id.</response>
    /// <response code="409">The account has no membership, so it gets no role (code NoMembership).</response>
    /// <response code="503">Membership couldn't be asked; nothing changed (code MembershipUnavailable).</response>
    [HttpPut]
    [ProblemCodes(StatusCodes.Status409Conflict, nameof(GiveMedlemOutcome.NoMembership))]
    [ProblemCodes(StatusCodes.Status503ServiceUnavailable, nameof(GiveMedlemOutcome.MembershipUnavailable))]
    [ProducesResponseType<TokenResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<Results<Ok<TokenResponse>, ProblemHttpResult>> PutMyMedlemRole(CancellationToken cancellationToken)
    {
        // The authentication handler accepted this header, so it holds a bearer token
        string bearerToken = Request.Headers[HeaderNames.Authorization].ToString()[BearerPrefix.Length..];
        if (!Guid.TryParse(User.GetAccountId(), out Guid accountId))
        {
            // Identity writes a Guid in sub; another value names no account
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "No such account.");
        }

        GiveMedlemResult result = await _handler.HandleAsync(new GiveMedlemCommand(accountId, bearerToken), cancellationToken).ConfigureAwait(false);
        switch (result.Outcome)
        {
            case GiveMedlemOutcome.Given when result.Token is not null:
                return TypedResults.Ok(new TokenResponse(result.Token.AccessToken, result.Token.ExpiresAt));
            case GiveMedlemOutcome.AccountNotFound:
                return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "No such account.");
            case GiveMedlemOutcome.NoMembership:
                return Problem(StatusCodes.Status409Conflict, "The account has no membership. Join first.", GiveMedlemOutcome.NoMembership);
            case GiveMedlemOutcome.MembershipUnavailable:
                return Problem(StatusCodes.Status503ServiceUnavailable, "Membership couldn't be asked. Try again.", GiveMedlemOutcome.MembershipUnavailable);
            default:
                throw new UnreachableException($"GiveMedlemOutcome.{result.Outcome} has no status code.");
        }
    }

    private static ProblemHttpResult Problem(int statusCode, string title, GiveMedlemOutcome code)
    {
        return TypedResults.Problem(
            statusCode: statusCode,
            title: title,
            extensions: new Dictionary<string, object?>(StringComparer.Ordinal) { ["code"] = code.ToString() });
    }
}
