namespace TrainingService.Domain;

/// <summary>What <see cref="TrainingProgram.AddSession"/> did.</summary>
public enum AddSessionResult
{
    /// <summary>The træningspas is in the PT-forløb.</summary>
    Added,

    /// <summary>The account is not the PT-forløb's trainer, so nothing was added.</summary>
    NotTheTrainer,
}
