namespace TrainingService.Domain;

/// <summary>Where <see cref="TrainerCalendar"/> is stored (#1110). The MongoDB implementation is in <c>Repositories</c>.</summary>
public interface ITrainerCalendarRepository
{
    /// <summary>Finds one personlig træner's calendar.</summary>
    /// <param name="personalTrainer">The account, as in the token's <c>sub</c>.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The calendar, or <see langword="null"/> when the personlig træner has never added a time.</returns>
    Task<TrainerCalendar?> FindAsync(string personalTrainer, CancellationToken cancellationToken);

    /// <summary>Stores the calendar: a new one is created, an existing one is replaced if nobody saved it since it was read.</summary>
    /// <param name="calendar">The calendar.</param>
    /// <param name="cancellationToken">Stops the save.</param>
    /// <exception cref="ConcurrencyConflictException">Another request saved the calendar since it was read.</exception>
    Task SaveAsync(TrainerCalendar calendar, CancellationToken cancellationToken);
}
