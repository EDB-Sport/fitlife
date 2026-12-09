using System.Diagnostics;
using FitLife.OpenApi;
using IdentityService.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace IdentityService.Api;

/// <summary>
/// Glemt adgangskode (#1097): a person sets a new password with the token of a Nulstillingslink. Open, as the person has no
/// token. <see cref="ResetPasswordHandler"/> does the work; this class only turns its answer into a status code.
/// </summary>
[ApiController]
[Route("password-reset/confirm")]
[AllowAnonymous]
public sealed class PasswordResetConfirmController : ControllerBase
{
    private readonly ResetPasswordHandler _handler;

    /// <summary>Creates the controller.</summary>
    /// <param name="handler">Sets a new password with a link's token.</param>
    public PasswordResetConfirmController(ResetPasswordHandler handler)
    {
        _handler = handler;
    }

    /// <summary>Sets a new password with the token of a Nulstillingslink. A link sets a password once, within its hour.</summary>
    /// <param name="request">The link's token and the new password.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <response code="204">The password is set: the next log-in takes the new one.</response>
    /// <response code="400">Nothing changed: no link has the token (UnknownLink), it was used (LinkAlreadyUsed), its hour is over (LinkExpired), or the new password is shorter than 8 characters (PasswordTooShort, and the link can still be used). Also when a field is missing.</response>
    [HttpPost]
    [Consumes("application/json")]
    [ProblemCodes(
        StatusCodes.Status400BadRequest,
        nameof(ResetPasswordOutcome.UnknownLink),
        nameof(ResetPasswordOutcome.LinkAlreadyUsed),
        nameof(ResetPasswordOutcome.LinkExpired),
        nameof(ResetPasswordOutcome.PasswordTooShort))]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<Results<NoContent, ProblemHttpResult>> PostConfirm(ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ResetPasswordOutcome outcome = await _handler.HandleAsync(new ResetPasswordCommand(request.Token, request.NewPassword), cancellationToken).ConfigureAwait(false);
        switch (outcome)
        {
            case ResetPasswordOutcome.PasswordReset:
                return TypedResults.NoContent();
            case ResetPasswordOutcome.UnknownLink:
                return Rejected(outcome, "No Nulstillingslink has this token.");
            case ResetPasswordOutcome.LinkAlreadyUsed:
                return Rejected(outcome, "The Nulstillingslink was used before.");
            case ResetPasswordOutcome.LinkExpired:
                return Rejected(outcome, "The Nulstillingslink has expired.");
            case ResetPasswordOutcome.PasswordTooShort:
                return Rejected(outcome, "The new password is shorter than 8 characters.");
            default:
                throw new UnreachableException($"ResetPasswordOutcome.{outcome} has no status code.");
        }
    }

    private static ProblemHttpResult Rejected(ResetPasswordOutcome outcome, string title)
    {
        return TypedResults.Problem(
            statusCode: StatusCodes.Status400BadRequest,
            title: title,
            extensions: new Dictionary<string, object?>(StringComparer.Ordinal) { ["code"] = outcome.ToString() });
    }
}
