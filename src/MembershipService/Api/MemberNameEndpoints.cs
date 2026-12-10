using System.Security.Claims;
using FitLife.Authentication;
using MembershipService.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace MembershipService.Api;

/// <summary>
/// The members' names. Staff see them on a class session (#1024). Other members see only the first names of those who chose
/// it (#1145).
/// </summary>
public static class MemberNameEndpoints
{
    /// <summary>
    /// Maps <c>GET /members/names?memberId={id}&amp;memberId={id}</c> for Træner and Admin, <c>GET /members/first-names</c> with
    /// the same query for Medlem, and <c>PUT /members/me/name-visibility</c> for the account in the token.
    /// </summary>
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
        app.MapGet("/members/first-names", GetFirstNames)
            .RequireAuthorization(FitLifePolicies.Medlem)
            .WithTags("Members")
            .WithName("GetMemberFirstNames")
            .WithSummary("The first names of the members asked for who chose to show them, in alphabetical order")
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);
        app.MapPut("/members/me/name-visibility", ChooseNameVisibility)
            .RequireAuthorization()
            .AddEndpointFilter(MemberEndpoints.RequireAccountId)
            .WithTags("Members")
            .WithName("ChooseMyNameVisibility")
            .WithSummary("The account in the token shows or hides its first name to other members on the same class session")
            .Produces(StatusCodes.Status401Unauthorized);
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

    // Only the names: the portal lists them, so it needs no ids with them
    private static async Task<Ok<List<string>>> GetFirstNames(
        [FromQuery(Name = "memberId")] Guid[] memberIds, IMemberRepository members, CancellationToken cancellationToken)
    {
        IReadOnlyList<Member> found = await members.FindByIdsAsync(memberIds, cancellationToken).ConfigureAwait(false);
        List<string> firstNames =
        [
            .. found.Where(member => member.ShowsFirstName).Select(member => member.FirstName).OfType<string>()
                .Order(StringComparer.OrdinalIgnoreCase),
        ];
        return TypedResults.Ok(firstNames);
    }

    private static async Task<Results<NoContent, NotFound, ValidationProblem>> ChooseNameVisibility(
        NameVisibilityRequest request, ClaimsPrincipal user, IMemberRepository members, CancellationToken cancellationToken)
    {
        if (request.Visible is not { } visible)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                ["visible"] = ["True or false is needed."],
            });
        }

        Member? member = await members.FindByAccountIdAsync(user.GetAccountId(), cancellationToken).ConfigureAwait(false);
        if (member is null)
        {
            return TypedResults.NotFound();
        }

        member.ChooseNameVisibility(visible);
        await members.SaveAsync(member, cancellationToken).ConfigureAwait(false);
        return TypedResults.NoContent();
    }
}
