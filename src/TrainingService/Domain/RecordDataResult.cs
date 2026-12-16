namespace TrainingService.Domain;

/// <summary>What <see cref="TrainingProgram.RecordTrainingData"/> and <see cref="TrainingProgram.RecordHealthData"/> did (#1113).</summary>
public enum RecordDataResult
{
    /// <summary>The data are on the træningspas.</summary>
    Recorded,

    /// <summary>The account is not the PT-forløb's trainer, so nothing was written.</summary>
    NotTheTrainer,

    /// <summary>The PT-forløb has no such træningspas.</summary>
    SessionNotFound,

    /// <summary>The member has not given the trainer their Samtykke now, so no helbredsdata were written.</summary>
    ConsentNotGiven,
}
