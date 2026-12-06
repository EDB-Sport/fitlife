using TrainingService.Domain;

namespace TrainingService.Tests.Domain;

/// <summary>
/// A member's Samtykke to share their helbredsdata with one personlig træner (#1112): given, withdrawn and given again, and
/// helbredsdata only for the trainer it was given to, while it is given (principle P4).
/// </summary>
public sealed class ConsentTests
{
    private static readonly Guid MemberId = Guid.Parse("5b1e2c3d-4f5a-4b6c-9d7e-8f9a0b1c2d3e");
    private static readonly Guid TrainerId = Guid.Parse("9c8b7a6d-5e4f-4a3b-8c2d-1e0f9a8b7c6d");
    private static readonly Guid OtherTrainerId = Guid.Parse("1a2b3c4d-5e6f-4a7b-8c9d-0e1f2a3b4c5d");
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);

    [Test]
    public void Give_ToATrainer_IsGivenToThatTrainerFromNow()
    {
        // Act
        var consent = Consent.Give(MemberId, TrainerId, Now);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(consent.MemberId, Is.EqualTo(MemberId));
            Assert.That(consent.TrainerId, Is.EqualTo(TrainerId));
            Assert.That(consent.GivenAt, Is.EqualTo(Now));
            Assert.That(consent.IsGiven, Is.True);
            Assert.That(consent.WithdrawnAt, Is.Null);
        });
    }

    [Test]
    public void Give_WithoutAMemberOrATrainer_IsRefused()
    {
        // Act and assert: a Samtykke is always one member's, to one trainer
        Assert.Multiple(() =>
        {
            Assert.Throws<ArgumentException>(() => Consent.Give(Guid.Empty, TrainerId, Now));
            Assert.Throws<ArgumentException>(() => Consent.Give(MemberId, Guid.Empty, Now));
        });
    }

    [Test]
    public void Withdraw_AGivenConsent_IsNoLongerGiven()
    {
        // Arrange
        var consent = Consent.Give(MemberId, TrainerId, Now);

        // Act
        bool withdrawn = consent.Withdraw(Now.AddDays(1));

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(withdrawn, Is.True);
            Assert.That(consent.IsGiven, Is.False);
            Assert.That(consent.WithdrawnAt, Is.EqualTo(Now.AddDays(1)));
        });
    }

    [Test]
    public void Withdraw_AConsentWithdrawnBefore_ChangesNothing()
    {
        // Arrange
        var consent = Consent.Give(MemberId, TrainerId, Now);
        consent.Withdraw(Now.AddDays(1));

        // Act
        bool withdrawn = consent.Withdraw(Now.AddDays(2));

        // Assert: the first withdrawal stands
        Assert.Multiple(() =>
        {
            Assert.That(withdrawn, Is.False);
            Assert.That(consent.WithdrawnAt, Is.EqualTo(Now.AddDays(1)));
        });
    }

    [Test]
    public void GiveAgain_AfterAWithdrawal_IsGivenFromTheNewTime()
    {
        // Arrange
        var consent = Consent.Give(MemberId, TrainerId, Now);
        consent.Withdraw(Now.AddDays(1));

        // Act
        bool changed = consent.GiveAgain(Now.AddDays(2));

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(changed, Is.True);
            Assert.That(consent.IsGiven, Is.True);
            Assert.That(consent.GivenAt, Is.EqualTo(Now.AddDays(2)));
            Assert.That(consent.WithdrawnAt, Is.Null);
        });
    }

    [Test]
    public void GiveAgain_WhileGiven_KeepsWhenItWasGiven()
    {
        // Arrange
        var consent = Consent.Give(MemberId, TrainerId, Now);

        // Act
        bool changed = consent.GiveAgain(Now.AddDays(2));

        // Assert: nothing changed, so there is nothing to save
        Assert.Multiple(() =>
        {
            Assert.That(changed, Is.False);
            Assert.That(consent.GivenAt, Is.EqualTo(Now));
        });
    }

    [Test]
    public void LetsRead_TheTrainerItIsGivenTo_WhileGiven()
    {
        // Arrange
        var consent = Consent.Give(MemberId, TrainerId, Now);

        // Act and assert
        Assert.That(consent.LetsRead(TrainerId), Is.True);
    }

    [Test]
    public void LetsRead_AnotherTrainer_IsRefused()
    {
        // Arrange: a Samtykke names one trainer, so it doesn't follow whoever the member's trainer becomes
        var consent = Consent.Give(MemberId, TrainerId, Now);

        // Act and assert
        Assert.That(consent.LetsRead(OtherTrainerId), Is.False);
    }

    [Test]
    public void LetsRead_AfterTheWithdrawal_IsRefused()
    {
        // Arrange
        var consent = Consent.Give(MemberId, TrainerId, Now);
        consent.Withdraw(Now.AddDays(1));

        // Act and assert: no helbredsdata without a given Samtykke
        Assert.That(consent.LetsRead(TrainerId), Is.False);
    }

    [Test]
    public void ReadHealthData_ByTheTrainer_IsLoggedWithWhoAndWhen()
    {
        // Arrange
        var consent = Consent.Give(MemberId, TrainerId, Now);

        // Act
        HealthDataRead? read = consent.ReadHealthData(TrainerId, Now.AddHours(3));

        // Assert
        Assert.That(read, Is.EqualTo(new HealthDataRead(MemberId, TrainerId, Now.AddHours(3))));
    }

    [Test]
    public void ReadHealthData_ByAnotherTrainerOrAfterTheWithdrawal_IsRefusedAndNotLogged()
    {
        // Arrange
        var consent = Consent.Give(MemberId, TrainerId, Now);
        HealthDataRead? byAnother = consent.ReadHealthData(OtherTrainerId, Now.AddHours(1));
        consent.Withdraw(Now.AddHours(2));

        // Act
        HealthDataRead? afterWithdrawal = consent.ReadHealthData(TrainerId, Now.AddHours(3));

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(byAnother, Is.Null);
            Assert.That(afterWithdrawal, Is.Null);
        });
    }
}
