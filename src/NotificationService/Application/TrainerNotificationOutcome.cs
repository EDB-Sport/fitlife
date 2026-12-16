namespace NotificationService.Application;

/// <summary>What became of a personlig træner's Notifikation (#1118). Each refusal is a <c>code</c> in the problem details.</summary>
public enum TrainerNotificationOutcome
{
    /// <summary>Stored and sent to each member.</summary>
    Sent,

    /// <summary>No text, or only spaces.</summary>
    TextMissing,

    /// <summary>A text longer than the limit.</summary>
    TextTooLong,

    /// <summary>The member has no PT-forløb with the trainer.</summary>
    NotYourMember,

    /// <summary>Sent to all, but the trainer has no active member.</summary>
    NoActiveMembers,

    /// <summary>Training didn't say who the trainer's members are.</summary>
    TrainingUnavailable,
}
