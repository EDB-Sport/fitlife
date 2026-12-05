using TrainingService.Domain;

namespace TrainingService.Tests.Domain;

/// <summary>A personlig træner's calendar of ledige tider (#1110, CONTEXT.md invariants 1 to 4).</summary>
public sealed class TrainerCalendarTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Tomorrow = Now.AddDays(1);
    private static readonly Guid Aarhus = new("11111111-1111-4111-8111-111111111111");
    private static readonly Guid Odense = new("22222222-2222-4222-8222-222222222222");

    [Test]
    public void Add_ATimeInTheFuture_IsInTheCalendar()
    {
        // Arrange
        var calendar = new TrainerCalendar("louise");
        var id = Guid.NewGuid();

        // Act
        AddTimeResult result = calendar.Add(id, Tomorrow, TimeSpan.FromMinutes(30), Aarhus, Now);

        // Assert
        AvailableTime time = calendar.Times.Single();
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(AddTimeResult.Added));
            Assert.That((time.Id, time.Start, time.Duration, time.CenterId, time.PickedBy), Is.EqualTo((id, Tomorrow, TimeSpan.FromMinutes(30), Aarhus, (Guid?)null)));
        });
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void Add_AStartNotAfterNow_IsRejected(int minutesFromNow)
    {
        // Arrange
        var calendar = new TrainerCalendar("louise");

        // Act
        AddTimeResult result = calendar.Add(Guid.NewGuid(), Now.AddMinutes(minutesFromNow), TimeSpan.FromMinutes(30), Aarhus, Now);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(AddTimeResult.StartNotInTheFuture));
            Assert.That(calendar.Times, Is.Empty);
        });
    }

    [Test]
    public void Add_ATimeThatOverlapsAnother_IsRejected()
    {
        // Arrange
        var calendar = new TrainerCalendar("louise");
        calendar.Add(Guid.NewGuid(), Tomorrow, TimeSpan.FromMinutes(60), Aarhus, Now);

        // Act: starts half way through the first, and at another centre, for the Træner can't be in two places
        AddTimeResult result = calendar.Add(Guid.NewGuid(), Tomorrow.AddMinutes(30), TimeSpan.FromMinutes(60), Odense, Now);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(AddTimeResult.OverlapsAnotherTime));
            Assert.That(calendar.Times, Has.Count.EqualTo(1));
        });
    }

    [TestCase(-30, 30)]
    [TestCase(60, 30)]
    public void Add_ATimeThatTouchesAnother_IsAdded(int minutesFromTheFirstStart, int minutes)
    {
        // Arrange
        var calendar = new TrainerCalendar("louise");
        calendar.Add(Guid.NewGuid(), Tomorrow, TimeSpan.FromMinutes(60), Aarhus, Now);

        // Act
        AddTimeResult result = calendar.Add(Guid.NewGuid(), Tomorrow.AddMinutes(minutesFromTheFirstStart), TimeSpan.FromMinutes(minutes), Aarhus, Now);

        // Assert
        Assert.That(result, Is.EqualTo(AddTimeResult.Added));
    }

    [TestCase(0, AddTimeResult.DurationUnderOneMinute)]
    [TestCase(-5, AddTimeResult.DurationUnderOneMinute)]
    [TestCase(241, AddTimeResult.DurationOverLimit)]
    public void Add_ALengthOutsideOneMinuteToFourHours_IsRejected(int minutes, AddTimeResult expected)
    {
        // Arrange
        var calendar = new TrainerCalendar("louise");

        // Act
        AddTimeResult result = calendar.Add(Guid.NewGuid(), Tomorrow, TimeSpan.FromMinutes(minutes), Aarhus, Now);

        // Assert
        Assert.That(result, Is.EqualTo(expected));
    }

    [Test]
    public void Remove_ATimeNobodyHasPicked_IsGone()
    {
        // Arrange
        var calendar = new TrainerCalendar("louise");
        var id = Guid.NewGuid();
        calendar.Add(id, Tomorrow, TimeSpan.FromMinutes(30), Aarhus, Now);

        // Act
        RemoveTimeResult result = calendar.Remove(id);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(RemoveTimeResult.Removed));
            Assert.That(calendar.Times, Is.Empty);
        });
    }

    [Test]
    public void Remove_ATimeAMemberHasPicked_IsRejectedAndStays()
    {
        // Arrange
        var picked = new AvailableTime(Guid.NewGuid(), Tomorrow, TimeSpan.FromMinutes(30), Aarhus, pickedBy: Guid.NewGuid());
        var calendar = new TrainerCalendar("louise", [picked]);

        // Act
        RemoveTimeResult result = calendar.Remove(picked.Id);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(RemoveTimeResult.TimePicked));
            Assert.That(calendar.Times, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public void Remove_ATimeThatIsNotInTheCalendar_IsNotFound()
    {
        // Arrange
        var calendar = new TrainerCalendar("louise");

        // Act
        RemoveTimeResult result = calendar.Remove(Guid.NewGuid());

        // Assert
        Assert.That(result, Is.EqualTo(RemoveTimeResult.NotFound));
    }

    [Test]
    public void Remove_ThenAddAtTheSameTime_IsAdded()
    {
        // Arrange
        var calendar = new TrainerCalendar("louise");
        var first = Guid.NewGuid();
        calendar.Add(first, Tomorrow, TimeSpan.FromMinutes(30), Aarhus, Now);
        calendar.Remove(first);

        // Act
        AddTimeResult result = calendar.Add(Guid.NewGuid(), Tomorrow, TimeSpan.FromMinutes(30), Aarhus, Now);

        // Assert
        Assert.That(result, Is.EqualTo(AddTimeResult.Added));
    }
}
