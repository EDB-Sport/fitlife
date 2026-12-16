namespace NotificationService.Application;

/// <summary>A personlig træner sends their own Notifikation (#1118).</summary>
/// <param name="TrainerAccountId">The trainer's account, from the token.</param>
/// <param name="BearerToken">The trainer's token, which Training is asked with.</param>
/// <param name="MemberId">The member, or null for all the trainer's active members.</param>
/// <param name="Text">The trainer's text.</param>
public sealed record CreateTrainerNotificationCommand(Guid TrainerAccountId, string BearerToken, Guid? MemberId, string? Text);
