namespace TrainingService.Repositories;

/// <summary>One ledige tid inside <see cref="TrainerCalendarDocument"/>.</summary>
internal sealed class AvailableTimeDocument
{
    public Guid Id { get; init; }

    /// <summary>In UTC. MongoDB stores a date to the millisecond.</summary>
    public DateTime Start { get; init; }

    public TimeSpan Duration { get; init; }

    public Guid CenterId { get; init; }

    public Guid? PickedBy { get; init; }
}
