using BookingService.Application;
using FitLife.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BookingService.Api;

/// <summary>The class sessions the calling Træner leads (#1143).</summary>
[ApiController]
[Route("class-sessions/mine")]
[Authorize(Roles = FitLifeRoles.Traener + "," + FitLifeRoles.Admin)]
public sealed class MyClassSessionsController : ControllerBase
{
    /// <summary>Lists the upcoming class sessions the token's account leads, by start, with who is on them. A cancelled one is left out.</summary>
    /// <remarks>Members by id only: Membership knows the names. Empty for an account that leads none.</remarks>
    /// <param name="getMyClassSessions">Reads the class sessions.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <response code="403">The token has neither the role Træner nor Admin.</response>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<MyClassSessionResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<MyClassSessionResponse>>> GetMine([FromServices] GetMyClassSessionsQueryHandler getMyClassSessions, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(getMyClassSessions);
        IReadOnlyList<MyClassSession> mine = await getMyClassSessions.Handle(new GetMyClassSessionsQuery(User.GetAccountId()), cancellationToken).ConfigureAwait(false);
        return Ok(mine.Select(led => new MyClassSessionResponse(ClassSessionResponse.Of(led.ClassSession), ParticipantsResponse.Of(led.Participants))).ToList());
    }
}
