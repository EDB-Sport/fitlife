using TrainingService.Domain;

namespace TrainingService.IntegrationTests.Calendar;

/// <summary>A repository that reads as the real one does, and whose every save finds that another request saved first.</summary>
/// <param name="inner">The real repository.</param>
internal sealed class StaleSaveRepository(ITrainerCalendarRepository inner) : ITrainerCalendarRepository
{
    public Task<TrainerCalendar?> FindAsync(string personalTrainer, CancellationToken cancellationToken)
    {
        return inner.FindAsync(personalTrainer, cancellationToken);
    }

    public Task SaveAsync(TrainerCalendar calendar, CancellationToken cancellationToken)
    {
        throw new ConcurrencyConflictException("Another request saved the calendar first.");
    }
}
