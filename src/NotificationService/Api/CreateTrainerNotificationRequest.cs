namespace NotificationService.Api;

/// <summary>A personlig træner's own Notifikation (#1118).</summary>
/// <param name="MemberId">The member it is for; leave it out to send it to all the trainer's active members.</param>
/// <param name="Text">The text, at most 500 characters.</param>
public sealed record CreateTrainerNotificationRequest(Guid? MemberId, string? Text);
