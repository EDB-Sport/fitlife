using TrainingService.Domain;

namespace TrainingService.IntegrationTests.Calendar;

/// <summary>How a Træner's calendar is stored in MongoDB (#1110).</summary>
public sealed class TrainerCalendarRepositoryTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 3, 9, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task Save_ThenFind_GivesTheSameTimes()
    {
        // Arrange
        using var factory = TrainingApiFactory.New();
        var louise = Guid.NewGuid();
        var member = Guid.NewGuid();
        var free = new AvailableTime(Guid.NewGuid(), Start, TimeSpan.FromMinutes(45), Guid.NewGuid());
        var picked = new AvailableTime(Guid.NewGuid(), Start.AddHours(2), TimeSpan.FromMinutes(30), Guid.NewGuid(), member);
        await factory.SaveAsync(new TrainerCalendar(louise.ToString(), [free, picked])).ConfigureAwait(false);

        // Act
        TrainerCalendar? found = await factory.FindAsync(louise).ConfigureAwait(false);

        // Assert
        Assert.That(
            found?.Times.Select(time => (time.Id, time.Start, time.Duration, time.CenterId, time.PickedBy)),
            Is.EqualTo(new[] { (free.Id, Start, TimeSpan.FromMinutes(45), free.CenterId, (Guid?)null), (picked.Id, Start.AddHours(2), TimeSpan.FromMinutes(30), picked.CenterId, (Guid?)member) }));
    }

    [Test]
    public async Task Find_OfATraenerWithoutACalendar_GivesNull()
    {
        // Arrange
        using var factory = TrainingApiFactory.New();

        // Act
        TrainerCalendar? found = await factory.FindAsync(Guid.NewGuid()).ConfigureAwait(false);

        // Assert
        Assert.That(found, Is.Null);
    }

    [Test]
    public async Task Save_OfACopyAnotherSaveHasOutdated_ThrowsConcurrencyConflict()
    {
        // Arrange
        using var factory = TrainingApiFactory.New();
        var louise = Guid.NewGuid();
        await factory.SaveAsync(new TrainerCalendar(louise.ToString())).ConfigureAwait(false);
        TrainerCalendar? first = await factory.FindAsync(louise).ConfigureAwait(false);
        TrainerCalendar? second = await factory.FindAsync(louise).ConfigureAwait(false);
        await factory.SaveAsync(first ?? throw new InvalidOperationException("Saved a moment ago.")).ConfigureAwait(false);

        // Act & Assert
        await Assert.ThatAsync(() => factory.SaveAsync(second ?? throw new InvalidOperationException("Saved a moment ago.")), Throws.TypeOf<ConcurrencyConflictException>()).ConfigureAwait(false);
    }
}
