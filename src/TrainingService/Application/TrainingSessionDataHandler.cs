using TrainingService.Domain;
using TrainingService.Repositories;

namespace TrainingService.Application;

/// <summary>
/// After a træningspas its personlige træner writes its træningsdata and helbredsdata (#1113): only on the trainer's own PT-forløb,
/// and helbredsdata only while the member's Samtykke to that trainer is given.
/// </summary>
/// <param name="programs">The stored PT-forløb.</param>
/// <param name="consents">The stored Samtykke.</param>
public sealed class TrainingSessionDataHandler(ITrainingProgramRepository programs, IConsentRepository consents)
{
    /// <summary>The trainer writes what was trained on a træningspas of their PT-forløb with the member.</summary>
    /// <param name="trainerId">The trainer's account id, from the token.</param>
    /// <param name="memberId">The member.</param>
    /// <param name="sessionId">The træningspas.</param>
    /// <param name="trainingData">The træningsdata.</param>
    /// <param name="cancellationToken">Stops the calls.</param>
    /// <returns>Done, or why not.</returns>
    public async Task<TrainingProgramOutcome> RecordTrainingDataAsync(
        Guid trainerId, Guid memberId, Guid sessionId, TrainingData trainingData, CancellationToken cancellationToken)
    {
        TrainingProgram? program = await programs.FindAsync(memberId, trainerId, cancellationToken).ConfigureAwait(false);
        if (program is null)
        {
            return TrainingProgramOutcome.ProgramNotFound;
        }

        return await SaveAsync(program, program.RecordTrainingData(sessionId, trainerId, trainingData), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The trainer writes the member's helbredsdata on a træningspas of their PT-forløb with the member.</summary>
    /// <param name="trainerId">The trainer's account id, from the token.</param>
    /// <param name="memberId">The member.</param>
    /// <param name="sessionId">The træningspas.</param>
    /// <param name="healthData">The helbredsdata.</param>
    /// <param name="cancellationToken">Stops the calls.</param>
    /// <returns>Done, or why not.</returns>
    public async Task<TrainingProgramOutcome> RecordHealthDataAsync(
        Guid trainerId, Guid memberId, Guid sessionId, HealthData healthData, CancellationToken cancellationToken)
    {
        TrainingProgram? program = await programs.FindAsync(memberId, trainerId, cancellationToken).ConfigureAwait(false);
        if (program is null)
        {
            return TrainingProgramOutcome.ProgramNotFound;
        }

        Consent? consent = await consents.FindAsync(memberId, trainerId, cancellationToken).ConfigureAwait(false);
        return await SaveAsync(program, program.RecordHealthData(sessionId, trainerId, healthData, consent), cancellationToken).ConfigureAwait(false);
    }

    private async Task<TrainingProgramOutcome> SaveAsync(TrainingProgram program, RecordDataResult result, CancellationToken cancellationToken)
    {
        TrainingProgramOutcome? refused = result switch
        {
            RecordDataResult.SessionNotFound => TrainingProgramOutcome.SessionNotFound,
            RecordDataResult.ConsentNotGiven => TrainingProgramOutcome.ConsentNotGiven,

            // The program was found by the token's trainer, so it is never another trainer's
            RecordDataResult.NotTheTrainer => TrainingProgramOutcome.ProgramNotFound,
            _ => null,
        };
        if (refused is { } outcome)
        {
            return outcome;
        }

        try
        {
            await programs.SaveAsync(program, cancellationToken).ConfigureAwait(false);
        }
        catch (ConcurrencyConflictException)
        {
            return TrainingProgramOutcome.ConcurrentChange;
        }

        return TrainingProgramOutcome.Done;
    }
}
