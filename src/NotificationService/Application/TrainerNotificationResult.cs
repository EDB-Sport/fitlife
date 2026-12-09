using NotificationService.Models;

namespace NotificationService.Application;

/// <summary>The answer to <see cref="CreateTrainerNotificationCommand"/> (#1118).</summary>
/// <param name="Outcome">Whether it was sent, or why not.</param>
/// <param name="Sent">The notifications sent, one per member; empty when refused.</param>
public sealed record TrainerNotificationResult(TrainerNotificationOutcome Outcome, IReadOnlyList<Notification> Sent)
{
    /// <summary>A refusal: nothing was sent.</summary>
    /// <param name="outcome">Why.</param>
    /// <returns>The answer.</returns>
    public static TrainerNotificationResult Refused(TrainerNotificationOutcome outcome)
    {
        return new TrainerNotificationResult(outcome, []);
    }
}
