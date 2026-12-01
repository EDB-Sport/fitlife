using FitLife.Authentication;
using IdentityService.Application;
using IdentityService.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IdentityService.Api;

/// <summary>The list of accounts over HTTP (#364). <see cref="GetAccountsHandler"/> does the work.</summary>
[ApiController]
[Route("accounts")]
public sealed class GetAccountsController : ControllerBase
{
    private readonly GetAccountsHandler _handler;

    /// <summary>Creates the controller.</summary>
    /// <param name="handler">Lists accounts.</param>
    public GetAccountsController(GetAccountsHandler handler)
    {
        _handler = handler;
    }

    /// <summary>Lists accounts with their id, e-mail address and roles, ordered by e-mail address. Needs a token with the role Træner or Admin: an Admin gets every account, a Træner only the accounts with the role Medlem, to choose a member in the notification log (#894).</summary>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <response code="200">Every account for an Admin, the accounts with the role Medlem for a Træner. Never a password or its hash.</response>
    /// <response code="401">No valid token.</response>
    /// <response code="403">The token has neither the role Træner nor Admin.</response>
    [HttpGet]
    [Authorize(Policy = FitLifePolicies.TraenerOrAdmin)]
    [ProducesErrorResponseType(typeof(void))] // 401 and 403 come from the authorization middleware, with no body
    [ProducesResponseType<IReadOnlyList<AccountResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<AccountResponse>>> GetAccounts(CancellationToken cancellationToken)
    {
        IReadOnlyList<Account> accounts = await _handler.HandleAsync(new GetAccountsQuery(MembersOnly: !User.IsInRole(FitLifeRoles.Admin)), cancellationToken).ConfigureAwait(false);
        return Ok(accounts.Select(AccountResponse.From).ToList());
    }
}
