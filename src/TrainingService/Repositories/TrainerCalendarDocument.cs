using MongoDB.Bson.Serialization.Attributes;

namespace TrainingService.Repositories;

/// <summary>How a Træner's calendar is stored in MongoDB: one document per personlig træner. Only <see cref="TrainerCalendarRepository"/> uses it.</summary>
internal sealed class TrainerCalendarDocument
{
    /// <summary>The personlig træner's account.</summary>
    [BsonId]
    public string PersonalTrainer { get; init; } = "";

    public List<AvailableTimeDocument> Times { get; init; } = [];

    /// <summary>Goes up by one on every save, so a save on a stale copy finds no document (optimistic concurrency).</summary>
    public int Version { get; init; }
}
