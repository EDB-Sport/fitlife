using FitLife.Authentication;
using MembershipService.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace MembershipService.Api;

/// <summary>The members' names, which staff see on a class session (#1024).</summary>
public static class MemberNameEndpoints
{
    /// <summary>Maps <c>GET /members/names?memberId={id}&amp;memberId={id}</c>, for Træner and Admin only.</summary>
    /// <param name="app">The routes.</param>
    /// <returns>The routes.</returns>
    public static IEndpointRouteBuilder MapMemberNameEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/members/names", GetNames)
            .RequireAuthorization(policy => policy.RequireRole(FitLifeRoles.Traener, FitLifeRoles.Admin))
            .WithTags("Members")
            .WithName("GetMemberNames")
            .WithSummary("The names of the members asked for. A member without a name is left out")
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);
        return app;
    }

    // One call for all the names on a list, so the page that shows them never calls once per member
    private static async Task<Ok<List<MemberNameResponse>>> GetNames(
        [FromQuery(Name = "memberId")] Guid[] memberIds, IMemberRepository members, CancellationToken cancellationToken)
    {
        IReadOnlyList<Member> found = await members.FindByIdsAsync(memberIds, cancellationToken).ConfigureAwait(false);
        var names = new List<MemberNameResponse>();
        foreach (Member member in found)
        {
            if (member.Name is { } name)
            {
                names.Add(new MemberNameResponse(member.Id, name));
            }
        }

        return TypedResults.Ok(names);
    }
}
