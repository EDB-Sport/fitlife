using System.Security.Claims;
using FitLife.Authentication;
using FitLife.OpenApi;
using Microsoft.AspNetCore.Http.HttpResults;
using NotificationService.Application;
using NotificationService.Models;

namespace NotificationService.Api;

/// <summary>The delivery log over HTTP: which notifications a member has got (#221), and a member's own (#1028).</summary>
public static class NotificationEndpoints
{
    /// <summary>
    /// Maps <c>GET /notifications?memberId={id}</c>, for the roles Træner and Admin (docs/domain/ACCESS.md), and
    /// <c>GET /notifications/mine</c> for Medlem, which reads only the token's own member.
    /// </summary>
    /// <param name="app">The routes.</param>
    /// <returns>The routes.</returns>
    public static IEndpointRouteBuilder MapNotificationEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/notifications", List)
            .RequireAuthorization(FitLifePolicies.TraenerOrAdmin)
            .WithTags("Notifications")
            .WithName("ListNotifications")
            .WithSummary("The notifications a member has got, newest first. For staff: an Admin reads all, a Træner only those from Booking")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);
        app.MapGet("/notifications/mine", Mine)
            .RequireAuthorization(FitLifePolicies.Medlem)
            .WithTags("Notifications")
            .WithName("GetMyNotifications")
            .WithSummary("The notifications of the member behind the token, newest first")
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithMetadata(new ProblemCodesAttribute(StatusCodes.Status503ServiceUnavailable, nameof(MyNotifications.MembershipUnavailable)));
        return app;
    }

    private static async Task<Results<Ok<IReadOnlyList<NotificationResponse>>, ProblemHttpResult>> List(
        string? memberId, ClaimsPrincipal user, GetDeliveryLogQueryHandler getDeliveryLog, CancellationToken cancellationToken)
    {
        // Text, not a Guid: the events carry member ids as strings (contracts/events/reservation-made)
        if (string.IsNullOrEmpty(memberId))
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Give the member id: /notifications?memberId={id}.");
        }

        IReadOnlyList<Notification> listed = await getDeliveryLog.Handle(new GetDeliveryLogQuery(memberId, user.IsInRole(FitLifeRoles.Admin)), cancellationToken).ConfigureAwait(false);
        return TypedResults.Ok<IReadOnlyList<NotificationResponse>>([.. listed.Select(ToResponse)]);
    }

    // The route has no member id, so a Medlem can read only their own notifications (#1028)
    private static async Task<Results<Ok<IReadOnlyList<NotificationResponse>>, ProblemHttpResult>> Mine(
        ClaimsPrincipal user, HttpContext http, GetMyNotificationsQueryHandler getMyNotifications, CancellationToken cancellationToken)
    {
        // A token without an account id belongs to no member
        if (!Guid.TryParse(user.GetAccountId(), out Guid accountId))
        {
            return TypedResults.Ok<IReadOnlyList<NotificationResponse>>([]);
        }

        string bearerToken = http.Request.Headers.Authorization.ToString()["Bearer ".Length..];
        MyNotifications answer = await getMyNotifications.Handle(new GetMyNotificationsQuery(accountId, bearerToken), cancellationToken).ConfigureAwait(false);
        if (answer.IsMembershipUnavailable)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Membership didn't answer. Try again.",
                extensions: new Dictionary<string, object?>(StringComparer.Ordinal) { ["code"] = nameof(MyNotifications.MembershipUnavailable) });
        }

        return TypedResults.Ok<IReadOnlyList<NotificationResponse>>([.. answer.Notifications.Select(ToResponse)]);
    }

    private static NotificationResponse ToResponse(Notification notification)
    {
        return new NotificationResponse(notification.Id, notification.MemberId, notification.Kind, notification.Text, notification.OccurredAt);
    }
}
