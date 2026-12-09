using IdentityService.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace IdentityService.Api;

/// <summary>
/// Glemt adgangskode (#1097): a person who has forgotten their password asks for a Nulstillingslink by e-mail. Open, as the
/// person has no token. It answers at once; <see cref="PasswordResetBackgroundService"/> makes and mails the link after it; <see cref="PasswordResetConfirmController"/>
/// sets the new password with the link.
/// </summary>
[ApiController]
[Route("password-reset")]
[AllowAnonymous]
public sealed class PasswordResetController : ControllerBase
{
    private readonly PendingPasswordResets _pending;

    /// <summary>Creates the controller.</summary>
    /// <param name="pending">Where the request waits to be handled after the answer.</param>
    public PasswordResetController(PendingPasswordResets pending)
    {
        _pending = pending;
    }

    /// <summary>
    /// Mails a Nulstillingslink, valid for one hour, when an account has the address. The answer is the same whether or not one
    /// has, and it doesn't wait for the mail, so nobody can find out who is a member from what it says or how long it takes.
    /// </summary>
    /// <param name="request">The e-mail address.</param>
    /// <response code="202">Taken: a link is mailed if an account has the address.</response>
    /// <response code="400">The body has no e-mail address.</response>
    [HttpPost]
    [Consumes("application/json")]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public StatusCodeHttpResult PostPasswordReset(CreatePasswordResetLinkRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        _pending.Add(new CreatePasswordResetLinkCommand(request.Email));
        return TypedResults.StatusCode(StatusCodes.Status202Accepted); // no Location: there is nothing to look up
    }
}
