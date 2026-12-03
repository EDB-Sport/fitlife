using System.Diagnostics;
using FitLife.Authentication;
using FitLife.OpenApi;
using IdentityService.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace IdentityService.Api;

/// <summary>
/// A logged-in person changes their own password (#1195). The account is the token's <c>sub</c>, never the body or the path; any
/// role may. <see cref="ChangePasswordHandler"/> does the work; this class only turns its answer into a status code.
/// </summary>
[ApiController]
[Route("accounts/me/password")]
[Authorize]
public sealed class AccountPasswordController : ControllerBase
{
    private readonly ChangePasswordHandler _handler;

    /// <summary>Creates the controller.</summary>
    /// <param name="handler">Changes passwords.</param>
    public AccountPasswordController(ChangePasswordHandler handler)
    {
        _handler = handler;
    }

    /// <summary>
    /// Changes the logged-in account's password, given the current one. A token issued before stays valid until it expires. The
    /// gateway limits the calls per client address, as it does log-ins.
    /// </summary>
    /// <param name="request">The current password and the new one.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <response code="204">The password is changed: the next log-in takes the new one.</response>
    /// <response code="400">The new password is shorter than 8 characters, or a password is missing.</response>
    /// <response code="404">No account has the token's id.</response>
    /// <response code="409">The current password is wrong, and nothing changed (code WrongPassword). Not 401, which means the token is missing or invalid.</response>
    [HttpPut]
    [Consumes("application/json")]
    [ProblemCodes(StatusCodes.Status409Conflict, nameof(ChangePasswordOutcome.WrongPassword))]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<Results<NoContent, ProblemHttpResult>> PutPassword(ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var accountId = Guid.Parse(User.GetAccountId());
        ChangePasswordOutcome outcome = await _handler.HandleAsync(new ChangePasswordCommand(accountId, request.CurrentPassword, request.NewPassword), cancellationToken).ConfigureAwait(false);
        switch (outcome)
        {
            case ChangePasswordOutcome.Changed:
                return TypedResults.NoContent();
            case ChangePasswordOutcome.AccountNotFound:
                return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "No such account.");
            case ChangePasswordOutcome.WrongPassword:
                return TypedResults.Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: "The current password is wrong.",
                    extensions: new Dictionary<string, object?>(StringComparer.Ordinal) { ["code"] = nameof(ChangePasswordOutcome.WrongPassword) });
            default:
                throw new UnreachableException($"ChangePasswordOutcome.{outcome} has no status code.");
        }
    }
}
