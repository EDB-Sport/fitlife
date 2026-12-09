namespace NotificationService.Clients;

/// <summary>Training's answer to who a personlig træner's members are (#1118).</summary>
/// <param name="IsUnavailable">Whether Training gave no usable answer.</param>
/// <param name="Members">The members, one per PT-forløb; empty when Training is unavailable.</param>
public sealed record TrainersMembers(bool IsUnavailable, IReadOnlyList<TrainersMember> Members)
{
    /// <summary>Gets the answer when Training can't be asked or answers something unreadable.</summary>
    public static TrainersMembers Unavailable { get; } = new(IsUnavailable: true, []);

    /// <summary>Training's answer with the given members.</summary>
    /// <param name="members">The trainer's members.</param>
    /// <returns>The answer.</returns>
    public static TrainersMembers Of(params TrainersMember[] members)
    {
        return new TrainersMembers(IsUnavailable: false, members);
    }
}
