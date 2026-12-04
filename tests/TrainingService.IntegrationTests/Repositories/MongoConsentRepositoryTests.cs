using TrainingService.Domain;
using TrainingService.Repositories;

namespace TrainingService.IntegrationTests.Repositories;

/// <summary>The Samtykke and the log of helbredsdata reads in the real MongoDB (#1112).</summary>
public sealed class MongoConsentRepositoryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task SaveAsync_AGivenThenWithdrawnConsent_IsFoundWithdrawnAndNoLongerListed()
    {
        // Arrange
        var consents = new MongoConsentRepository(MongoDbFixture.NewDatabase());
        var memberId = Guid.NewGuid();
        var trainerId = Guid.NewGuid();
        var consent = Consent.Give(memberId, trainerId, Now);
        await consents.SaveAsync(consent, CancellationToken.None).ConfigureAwait(false);
        consent.Withdraw(Now.AddDays(1));

        // Act: the second save replaces the first, so one Samtykke per member and trainer
        await consents.SaveAsync(consent, CancellationToken.None).ConfigureAwait(false);
        Consent? found = await consents.FindAsync(memberId, trainerId, CancellationToken.None).ConfigureAwait(false);
        IReadOnlyList<Consent> given = await consents.ListGivenAsync(memberId, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(found, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(found!.TrainerId, Is.EqualTo(trainerId));
            Assert.That(found.GivenAt, Is.EqualTo(Now));
            Assert.That(found.WithdrawnAt, Is.EqualTo(Now.AddDays(1)));
            Assert.That(given, Is.Empty);
        });
    }

    [Test]
    public async Task ListGivenAsync_TwoTrainers_ListsOnlyTheMembersGivenOnes()
    {
        // Arrange
        var consents = new MongoConsentRepository(MongoDbFixture.NewDatabase());
        var memberId = Guid.NewGuid();
        var first = Consent.Give(memberId, Guid.NewGuid(), Now);
        var second = Consent.Give(memberId, Guid.NewGuid(), Now.AddHours(1));
        var someoneElses = Consent.Give(Guid.NewGuid(), first.TrainerId, Now);
        foreach (Consent consent in new[] { second, first, someoneElses })
        {
            await consents.SaveAsync(consent, CancellationToken.None).ConfigureAwait(false);
        }

        // Act
        IReadOnlyList<Consent> given = await consents.ListGivenAsync(memberId, CancellationToken.None).ConfigureAwait(false);

        // Assert: the oldest first
        Assert.That(given.Select(consent => consent.TrainerId), Is.EqualTo(new[] { first.TrainerId, second.TrainerId }));
    }

    [Test]
    public async Task HealthDataReadLog_TwoReads_ListsTheMembersNewestFirst()
    {
        // Arrange
        var log = new MongoHealthDataReadLog(MongoDbFixture.NewDatabase());
        var memberId = Guid.NewGuid();
        var trainerId = Guid.NewGuid();
        var older = new HealthDataRead(memberId, trainerId, Now);
        var newer = new HealthDataRead(memberId, trainerId, Now.AddHours(1));
        await log.AddAsync(older, CancellationToken.None).ConfigureAwait(false);
        await log.AddAsync(newer, CancellationToken.None).ConfigureAwait(false);
        await log.AddAsync(new HealthDataRead(Guid.NewGuid(), trainerId, Now), CancellationToken.None).ConfigureAwait(false);

        // Act
        IReadOnlyList<HealthDataRead> reads = await log.ListForMemberAsync(memberId, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(reads, Is.EqualTo(new[] { newer, older }));
    }
}
