using IdentityService.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace IdentityService.Api;

/// <summary>
/// Glemt adgangskode (#1097): a person who has forgotten their password asks for a Nulstillingslink by e-mail. Open, as the
/// person has no token. <see cref="CreatePasswordResetLinkHandler"/> does the work; <see cref="PasswordResetConfirmController"/>
/// sets the new password with the link.
/// </summary>
[ApiController]
[Route("password-reset")]
[AllowAnonymous]
public sealed class PasswordResetController : ControllerBase
{
    private readonly CreatePasswordResetLinkHandler _handler;

    /// <summary>Creates the controller.</summary>
    /// <param name="handler">Mails Nulstillingslinks.</param>
    public PasswordResetController(CreatePasswordResetLinkHandler handler)
    {
        _handler = handler;
    }

    /// <summary>
    /// Mails a Nulstillingslink, valid for one hour, when an account has the address. The answer is the same whether or not one
    /// has, so nobody can find out who is a member.
    /// </summary>
    /// <param name="request">The e-mail address.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <response code="202">Taken: a link is mailed if an account has the address.</response>
    /// <response code="400">The body has no e-mail address.</response>
    [HttpPost]
    [Consumes("application/json")]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<StatusCodeHttpResult> PostPasswordReset(CreatePasswordResetLinkRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await _handler.HandleAsync(new CreatePasswordResetLinkCommand(request.Email), cancellationToken).ConfigureAwait(false);
        return TypedResults.StatusCode(StatusCodes.Status202Accepted); // no Location: there is nothing to look up
    }
}
