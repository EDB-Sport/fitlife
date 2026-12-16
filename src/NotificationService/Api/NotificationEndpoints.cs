using System.Security.Claims;
using FitLife.Authentication;
using FitLife.OpenApi;
using Microsoft.AspNetCore.Http.HttpResults;
using NotificationService.Application;
using NotificationService.Models;

namespace NotificationService.Api;

/// <summary>
/// The delivery log over HTTP: which notifications a member has got (#221), and a member's own (#1028); and a personlig
/// træner's own Notifikation to their members (#1118).
/// </summary>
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
        app.MapPost("/notifications/from-trainer", SendFromTrainer)
            .RequireAuthorization(FitLifePolicies.TraenerOrAdmin)
            .WithTags("Notifications")
            .WithName("CreateTrainerNotification")
            .WithSummary("A personlig træner's own notification to one of their members, or to all their active members; each says who sent it")
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithMetadata(new ProblemCodesAttribute(
                StatusCodes.Status400BadRequest,
                nameof(TrainerNotificationOutcome.TextMissing),
                nameof(TrainerNotificationOutcome.TextTooLong),
                nameof(TrainerNotificationOutcome.NotYourMember),
                nameof(TrainerNotificationOutcome.NoActiveMembers)))
            .WithMetadata(new ProblemCodesAttribute(StatusCodes.Status503ServiceUnavailable, nameof(TrainerNotificationOutcome.TrainingUnavailable)));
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

    // Training is asked with the trainer's own token, so it answers only the trainer's own PT-forløb (#1118)
    private static async Task<Results<Ok<IReadOnlyList<NotificationResponse>>, ProblemHttpResult>> SendFromTrainer(
        CreateTrainerNotificationRequest request, ClaimsPrincipal user, HttpContext http, CreateTrainerNotificationHandler send, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        _ = Guid.TryParse(user.GetAccountId(), out Guid trainerAccountId);
        string bearerToken = http.Request.Headers.Authorization.ToString()["Bearer ".Length..];
        TrainerNotificationResult result = await send.Handle(new CreateTrainerNotificationCommand(trainerAccountId, bearerToken, request.MemberId, request.Text), cancellationToken)
            .ConfigureAwait(false);
        (int status, string title) = result.Outcome switch
        {
            TrainerNotificationOutcome.Sent => (StatusCodes.Status200OK, string.Empty),
            TrainerNotificationOutcome.TextMissing => (StatusCodes.Status400BadRequest, "Write a text."),
            TrainerNotificationOutcome.TextTooLong => (StatusCodes.Status400BadRequest, $"The text is longer than {Notification.TrainerTextMaxLength} characters."),
            TrainerNotificationOutcome.NotYourMember => (StatusCodes.Status400BadRequest, "The member has no PT-forløb with you."),
            TrainerNotificationOutcome.NoActiveMembers => (StatusCodes.Status400BadRequest, "You have no active members."),
            _ => (StatusCodes.Status503ServiceUnavailable, "Training didn't answer. Try again."),
        };
        if (result.Outcome != TrainerNotificationOutcome.Sent)
        {
            return TypedResults.Problem(
                statusCode: status,
                title: title,
                extensions: new Dictionary<string, object?>(StringComparer.Ordinal) { ["code"] = result.Outcome.ToString() });
        }

        return TypedResults.Ok<IReadOnlyList<NotificationResponse>>([.. result.Sent.Select(ToResponse)]);
    }

    private static NotificationResponse ToResponse(Notification notification)
    {
        return new NotificationResponse(notification.Id, notification.MemberId, notification.Kind, notification.Text, notification.OccurredAt, notification.SentBy);
    }
}
