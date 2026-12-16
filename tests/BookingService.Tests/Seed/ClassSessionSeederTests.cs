using BookingService.Application;
using BookingService.Domain;
using BookingService.Models;
using BookingService.Seed;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace BookingService.Tests.Seed;

/// <summary>The demo data: six centres, class types, and class sessions that can be reserved for the next 4 weeks (#255).</summary>
public sealed partial class ClassSessionSeederTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan FourWeeks = TimeSpan.FromDays(28);

    private FakeTimeProvider _clock = new(Now);
    private StoredClassSessions _classSessions = new();
    private StoredReferenceData _referenceData = new();
    private ClassSessionSeedStatus _status = new();

    [SetUp]
    public void StartWithAnEmptyDatabase()
    {
        _clock = new FakeTimeProvider(Now);
        _classSessions = new StoredClassSessions();
        _referenceData = new StoredReferenceData();
        _status = new ClassSessionSeedStatus();
    }

    [Test]
    public async Task SeedAsync_OnAnEmptyDatabase_StoresTheDemoData()
    {
        // Arrange
        using ClassSessionSeeder seeder = Seeder();

        // Act
        await seeder.SeedAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_referenceData.Centers.Values.Select(center => center.Name).Order(StringComparer.Ordinal), Is.EqualTo(Enumerable.Range(1, 6).Select(number => $"FitLife Center {number}")));
            Assert.That(_referenceData.ClassTypes, Has.Count.GreaterThanOrEqualTo(2));
            Assert.That(_referenceData.Centers.Keys, Is.SubsetOf(_classSessions.All.Select(classSession => classSession.CenterId).Distinct()));
            Assert.That(_referenceData.Centers.Keys, Is.SupersetOf(_classSessions.All.Select(classSession => classSession.CenterId).Distinct()));
            Assert.That(_classSessions.All.Select(classSession => classSession.ClassTypeId).Distinct(), Is.SubsetOf(_referenceData.ClassTypes.Keys));
        });
    }

    [Test]
    public async Task SeedAsync_OnAnEmptyDatabase_StoresPersonalTrainingAsAClassTypeWithoutClassSessions()
    {
        // Arrange
        using ClassSessionSeeder seeder = Seeder();

        // Act
        await seeder.SeedAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert: a Træner opens the times (#1144)
        Assert.Multiple(() =>
        {
            Assert.That(_referenceData.ClassTypes[PersonalTraining.ClassTypeId].Name, Is.EqualTo("Personlig træning"));
            Assert.That(_classSessions.All.Any(classSession => classSession.IsPersonalTraining), Is.False);
        });
    }

    [Test]
    public async Task SeedAsync_OnAnEmptyDatabase_StoresOnlyClassSessionsThatCanBeReservedOrHaveAWaitlist()
    {
        // Arrange
        using ClassSessionSeeder seeder = Seeder();

        // Act
        await seeder.SeedAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert: a class session with a free seat can be reserved; a full one can be waited for (#1107)
        Assert.Multiple(() =>
        {
            Assert.That(_classSessions.All, Is.Not.Empty);
            Assert.That(_classSessions.All.Where(classSession => classSession.FreeSeats > 0).Select(classSession => classSession.Reserve(Guid.NewGuid(), _clock)), Is.All.EqualTo(ReservationResult.Made));
            Assert.That(_classSessions.All.Where(classSession => classSession.FreeSeats == 0).Select(classSession => classSession.JoinWaitlist(Guid.NewGuid(), _clock)), Is.All.EqualTo(WaitlistResult.Joined));
        });
    }

    [Test]
    public async Task SeedAsync_OnAnEmptyDatabase_FillsSomeUpcomingClassSessionsAndPutsMembersOnTheWaitlist()
    {
        // Arrange
        using ClassSessionSeeder seeder = Seeder();

        // Act
        await seeder.SeedAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert: the waitlist can be tried without filling a class session by hand (#1107), also in the first days
        ClassSession[] full = [.. _classSessions.All.Where(classSession => classSession.FreeSeats == 0)];
        ClassSession[] fullThisWeek = [.. full.Where(classSession => classSession.StartTime < Now.AddDays(7))];
        Assert.Multiple(() =>
        {
            Assert.That(fullThisWeek, Has.Length.GreaterThanOrEqualTo(2));
            Assert.That(fullThisWeek.Count(classSession => classSession.Waitlist.Count > 0), Is.GreaterThanOrEqualTo(1));
            Assert.That(full, Has.Length.LessThan(_classSessions.All.Count / 4), "Most class sessions must still have free seats.");
            // The smoke, flow and MCP tests reserve the first class session of the schedule
            Assert.That(_classSessions.All.MinBy(classSession => classSession.StartTime)?.FreeSeats, Is.GreaterThan(0), "The schedule's first class session is full.");
        });
    }

    [Test]
    public async Task SeedAsync_FullClassSessions_AreTakenByTheSameSeededDemoMembersOnEveryRun()
    {
        // Arrange
        using ClassSessionSeeder seeder = Seeder();
        await seeder.SeedAsync(CancellationToken.None).ConfigureAwait(false);
        Guid[] firstRun = [.. _classSessions.All.SelectMany(classSession => classSession.Reservations.Select(reservation => reservation.MemberId).Concat(classSession.Waitlist.Select(entry => entry.MemberId))).Distinct()];
        _classSessions = new StoredClassSessions();
        using ClassSessionSeeder onAnotherDatabase = Seeder();

        // Act: another database, so every class session is added again
        await onAnotherDatabase.SeedAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert: fixed ids, so they are never a demo log-in's member (Membership gives those a new id)
        Guid[] secondRun = [.. _classSessions.All.SelectMany(classSession => classSession.Reservations.Select(reservation => reservation.MemberId).Concat(classSession.Waitlist.Select(entry => entry.MemberId))).Distinct()];
        Assert.Multiple(() =>
        {
            Assert.That(firstRun, Is.Not.Empty);
            Assert.That(secondRun, Is.EquivalentTo(firstRun));
        });
    }

    [Test]
    public async Task SeedAsync_RunTwice_LeavesTheSameDemoDataAndKeepsReservations()
    {
        // Arrange
        using ClassSessionSeeder seeder = Seeder();
        await seeder.SeedAsync(CancellationToken.None).ConfigureAwait(false);
        ClassSession reserved = _classSessions.All.First(classSession => classSession.FreeSeats > 0);
        reserved.Reserve(Guid.NewGuid(), _clock);
        int seatsAndEntriesBefore = _classSessions.All.Sum(classSession => classSession.Reservations.Count + classSession.Waitlist.Count);
        Guid[] idsBefore = [.. _classSessions.All.Select(classSession => classSession.Id)];

        // Act
        await seeder.SeedAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_classSessions.All.Select(classSession => classSession.Id), Is.EquivalentTo(idsBefore));
            Assert.That(_classSessions.Get(reserved.Id)?.Reservations, Has.Count.EqualTo(1));
            Assert.That(_classSessions.All.Sum(classSession => classSession.Reservations.Count + classSession.Waitlist.Count), Is.EqualTo(seatsAndEntriesBefore), "A second run added reservations or waitlist entries.");
            Assert.That(_referenceData.Centers, Has.Count.EqualTo(6));
        });
    }

    [Test]
    public async Task SeedAsync_AWeekLater_TopsTheScheduleUpToFourWeeksFromThenAndKeepsWhatExists()
    {
        // Arrange
        using ClassSessionSeeder seeder = Seeder();
        await seeder.SeedAsync(CancellationToken.None).ConfigureAwait(false);
        Guid[] idsBefore = [.. _classSessions.All.Select(classSession => classSession.Id)];
        DateTimeOffset lastStartBefore = _classSessions.All.Max(classSession => classSession.StartTime);
        _clock.Advance(TimeSpan.FromDays(7));

        // Act
        await seeder.SeedAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        DateTimeOffset lastStart = _classSessions.All.Max(classSession => classSession.StartTime);
        Assert.Multiple(() =>
        {
            Assert.That(_classSessions.All.Select(classSession => classSession.Id), Is.SupersetOf(idsBefore));
            Assert.That(lastStart, Is.EqualTo(lastStartBefore.AddDays(7)));
            Assert.That(lastStart, Is.LessThanOrEqualTo(_clock.GetUtcNow() + FourWeeks));
        });
    }

    [Test]
    public async Task ExecuteAsync_AfterTheSeed_MarksItFinished()
    {
        // Arrange
        using ClassSessionSeeder seeder = Seeder();

        // Act
        await RunAsync(seeder).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_status.HasFinished, Is.True);
            Assert.That(_classSessions.All, Is.Not.Empty);
        });
    }

    [Test]
    public async Task ExecuteAsync_WhenTheSeedFails_LogsAnErrorAndDoesNotStopTheHost()
    {
        // Arrange
        var logger = new ErrorCountingLogger();
        using ClassSessionSeeder seeder = Seeder(new FailingReferenceData(), logger);

        // Act: the background work ends without an exception, so the host keeps running
        await RunAsync(seeder).ConfigureAwait(false);

        // Assert: one error, and /health stays unhealthy since the demo data isn't there
        Assert.That((logger.Errors, _status.HasFinished), Is.EqualTo((1, false)));
    }

    [Test]
    public async Task ExecuteAsync_WhenCancelled_PassesTheCancellationOn()
    {
        // Arrange
        using ClassSessionSeeder seeder = Seeder(new FailingReferenceData(new OperationCanceledException()), new ErrorCountingLogger());

        // Act & Assert
        await Assert.ThatAsync(() => RunAsync(seeder), Throws.InstanceOf<OperationCanceledException>()).ConfigureAwait(false);
    }

    /// <summary>Starts the seeder as the host does, and waits for its background work.</summary>
    private static async Task RunAsync(ClassSessionSeeder seeder)
    {
        await seeder.StartAsync(CancellationToken.None).ConfigureAwait(false);
        await (seeder.ExecuteTask ?? Task.CompletedTask).ConfigureAwait(false);
    }

    private ClassSessionSeeder Seeder()
    {
        return Seeder(_referenceData, NullLogger<ClassSessionSeeder>.Instance);
    }

    private ClassSessionSeeder Seeder(IReferenceDataWriter referenceData, ILogger<ClassSessionSeeder> logger)
    {
        ServiceProvider services = new ServiceCollection()
            .AddSingleton<IClassSessionRepository>(_classSessions)
            .AddSingleton(referenceData)
            .BuildServiceProvider();
        return new ClassSessionSeeder(services.GetRequiredService<IServiceScopeFactory>(), _status, _clock, logger);
    }

    /// <summary>Reference data whose every write fails, as a MongoDB write or log-in error would.</summary>
    private sealed class FailingReferenceData(Exception? failure = null) : IReferenceDataWriter
    {
        public Task SaveCenterAsync(Center center, CancellationToken cancellationToken)
        {
            throw failure ?? new InvalidOperationException("The write failed.");
        }

        public Task SaveClassTypeAsync(ClassType classType, CancellationToken cancellationToken)
        {
            throw failure ?? new InvalidOperationException("The write failed.");
        }
    }

    /// <summary>Counts the error log lines.</summary>
    private sealed class ErrorCountingLogger : ILogger<ClassSessionSeeder>
    {
        public int Errors { get; private set; }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return true;
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Error)
            {
                Errors++;
            }
        }
    }

    /// <summary>Class sessions kept in memory; a stored class session is the same object on every read.</summary>
    private sealed class StoredClassSessions : IClassSessionRepository
    {
        private readonly Dictionary<Guid, ClassSession> _stored = [];

        public List<ClassSession> All => [.. _stored.Values];

        public ClassSession? Get(Guid id)
        {
            return _stored.GetValueOrDefault(id);
        }

        public Task<IReadOnlyList<ClassSession>> ListAsync(Guid? centerId, DateTimeOffset startsAfter, CancellationToken cancellationToken)
        {
            return Task.FromResult<IReadOnlyList<ClassSession>>([.. _stored.Values.Where(classSession => classSession.StartTime > startsAfter)]);
        }

        public Task<IReadOnlyList<ClassSession>> ListInWindowAsync(
            Guid? centerId, Guid? classTypeId, DateTimeOffset from, DateTimeOffset until, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The seeder reads no window.");
        }

        public Task<ClassSession?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
        {
            return Task.FromResult(Get(id));
        }

        public Task<IReadOnlyList<ClassSession>> GetUpcomingForMemberAsync(Guid memberId, DateTimeOffset now, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The seeder reads no member's list.");
        }

        public Task<IReadOnlyList<ClassSession>> ListByInstructorAsync(string instructorAccountId, DateTimeOffset startsAfter, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The seeder reads no instructor's list.");
        }

        public Task AddAsync(ClassSession classSession, CancellationToken cancellationToken)
        {
            // MongoDB refuses a second document with the same id, so a seeder that adds twice fails here too
            _stored.Add(classSession.Id, classSession);
            return Task.CompletedTask;
        }

        public Task SaveAsync(ClassSession classSession, IReadOnlyList<PendingEvent> pendingEvents, CancellationToken cancellationToken)
        {
            return SaveAsync(classSession, cancellationToken);
        }

        public Task SaveAsync(ClassSession classSession, CancellationToken cancellationToken)
        {
            _stored[classSession.Id] = classSession;
            return Task.CompletedTask;
        }
    }

    private sealed class StoredReferenceData : IReferenceDataWriter
    {
        public Dictionary<Guid, Center> Centers { get; } = [];

        public Dictionary<Guid, ClassType> ClassTypes { get; } = [];

        public Task SaveCenterAsync(Center center, CancellationToken cancellationToken)
        {
            Centers[center.Id] = center;
            return Task.CompletedTask;
        }

        public Task SaveClassTypeAsync(ClassType classType, CancellationToken cancellationToken)
        {
            ClassTypes[classType.Id] = classType;
            return Task.CompletedTask;
        }
    }
}
