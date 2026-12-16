using BookingService.Application;
using BookingService.Domain;
using BookingService.Models;
using FitLife.Health;

namespace BookingService.Seed;

/// <summary>
/// Loads the demo data in the background after start-up, when <c>Seed:Enabled</c> is true (Development and compose): six centres, four class types,
/// and two class sessions per centre and day for the next 4 weeks (#255). A few of them are full, some with a waitlist, so the
/// waitlist can be tried (#1107). Every run tops the schedule up to 4 weeks from that
/// run's now and keeps what is stored, reservations included, so a restart or a redeploy refreshes it (decision on #217). Until
/// MongoDB answers it tries again, so the service can start together with it. Any other failure is logged as one error, and the
/// service runs without the demo data. /health is unhealthy until the seed has finished (<see cref="ClassSessionSeedHealthCheck"/>).
/// </summary>
public sealed partial class ClassSessionSeeder : BackgroundService
{
    private const int ClassSessionsPerCenterAndDay = 2;

    // Days 1 to 27: the last class session still starts within 4 weeks of now, so each one can be reserved (#159)
    private const int DaysAhead = 27;
    private static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(2);

    // The six centres and the class types of the demo. The case gives six centres but no names [PB p. 3]: made up
    private static readonly Center[] Centers =
    [
        new(new Guid("6f1c2d1e-0000-4000-8000-000000000001"), "FitLife Center 1"),
        new(new Guid("6f1c2d1e-0000-4000-8000-000000000002"), "FitLife Center 2"),
        new(new Guid("6f1c2d1e-0000-4000-8000-000000000003"), "FitLife Center 3"),
        new(new Guid("6f1c2d1e-0000-4000-8000-000000000004"), "FitLife Center 4"),
        new(new Guid("6f1c2d1e-0000-4000-8000-000000000005"), "FitLife Center 5"),
        new(new Guid("6f1c2d1e-0000-4000-8000-000000000006"), "FitLife Center 6"),
    ];

    private static readonly ClassType[] ClassTypes =
    [
        new(new Guid("7a2b3c4d-0000-4000-8000-000000000001"), "Spinning"),
        new(new Guid("7a2b3c4d-0000-4000-8000-000000000002"), "Yoga"),
        new(new Guid("7a2b3c4d-0000-4000-8000-000000000003"), "Crossfit"),
    ];

    // Not one of the class types above: they get class sessions, but a Træner opens the times for personal training (#1144)
    private static readonly ClassType PersonalTrainingType = new(PersonalTraining.ClassTypeId, "Personlig træning");

    // The last 8 bytes of every seeded class session id, so the ids can't clash with ids Guid.NewGuid() gives
    private static readonly byte[] SeededIdTail = [0x5e, 0xed, 0xde, 0x00, 0x00, 0x00, 0x02, 0x55];

    // Seeded demo members, who take the seats of the full class sessions (#1107). Fixed ids with their own tail, so they are
    // never a demo log-in's member: Membership gives those a new id, and a demo log-in can still join the waitlist
    private static readonly byte[] DemoMemberIdTail = [0x5e, 0xed, 0xde, 0x00, 0x00, 0x00, 0x0e, 0xb0];
    private const int DemoWaitlistEntries = 2;

    private static readonly Instructor[] Instructors = [new("Mette"), new("Jonas"), new("Sara")];
    private static readonly TimeSpan ClassSessionDuration = TimeSpan.FromMinutes(60);

    private readonly IServiceScopeFactory _scopes;
    private readonly ClassSessionSeedStatus _status;
    private readonly TimeProvider _clock;
    private readonly ILogger<ClassSessionSeeder> _logger;

    /// <summary>Creates the seeder.</summary>
    /// <param name="scopes">Gives the seeder its own repositories.</param>
    /// <param name="status">Told when the seed has finished, for /health.</param>
    /// <param name="clock">Tells today's date.</param>
    /// <param name="logger">Logs what was loaded.</param>
    public ClassSessionSeeder(IServiceScopeFactory scopes, ClassSessionSeedStatus status, TimeProvider clock, ILogger<ClassSessionSeeder> logger)
    {
        _scopes = scopes;
        _status = status;
        _clock = clock;
        _logger = logger;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (true)
        {
            try
            {
                await SeedAsync(stoppingToken).ConfigureAwait(false);
                _status.MarkFinished();
                return;
            }
            catch (TimeoutException exception)
            {
                LogMongoDbNotReady(exception, RetryAfter.TotalSeconds);
                await Task.Delay(RetryAfter, _clock, stoppingToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException) // a failed seed must not stop the service (#255)
            {
                LogSeedFailed(exception);
                return;
            }
        }
    }

    /// <summary>Stores the centres and class types, and adds every class session of the next 4 weeks that isn't stored yet.</summary>
    /// <param name="cancellationToken">Stops the seed.</param>
    internal async Task SeedAsync(CancellationToken cancellationToken)
    {
        using IServiceScope scope = _scopes.CreateScope();
        IReferenceDataWriter referenceData = scope.ServiceProvider.GetRequiredService<IReferenceDataWriter>();
        foreach (Center center in Centers)
        {
            await referenceData.SaveCenterAsync(center, cancellationToken).ConfigureAwait(false);
        }

        foreach (ClassType classType in ClassTypes.Append(PersonalTrainingType))
        {
            await referenceData.SaveClassTypeAsync(classType, cancellationToken).ConfigureAwait(false);
        }

        IClassSessionRepository repository = scope.ServiceProvider.GetRequiredService<IClassSessionRepository>();
        DateOnly today = DanishDate.Today(_clock);
        int added = 0;
        for (int day = 1; day <= DaysAhead; day++)
        {
            added += await AddMissingClassSessionsAsync(repository, today.AddDays(day), _clock, cancellationToken).ConfigureAwait(false);
        }

        LogSeeded(added);
    }

    /// <summary>Adds the class sessions of one day that aren't stored yet, and says how many it added.</summary>
    private static async Task<int> AddMissingClassSessionsAsync(IClassSessionRepository repository, DateOnly date, TimeProvider clock, CancellationToken cancellationToken)
    {
        int added = 0;
        for (int centerIndex = 0; centerIndex < Centers.Length; centerIndex++)
        {
            for (int slot = 0; slot < ClassSessionsPerCenterAndDay; slot++)
            {
                Guid id = SeededId(date, centerIndex, slot);
                if (await repository.GetByIdAsync(id, cancellationToken).ConfigureAwait(false) is null)
                {
                    ClassSession classSession = ClassSessionAt(id, date, centerIndex, slot);
                    FillWithDemoMembers(classSession, date, centerIndex, slot, clock);
                    await repository.AddAsync(classSession, cancellationToken).ConfigureAwait(false);
                    added++;
                }
            }
        }

        return added;
    }

    /// <summary>The same id for the same date, centre and slot on every run, so a later run sees what an earlier one stored.</summary>
    private static Guid SeededId(DateOnly date, int centerIndex, int slot)
    {
        return new Guid(date.DayNumber, (short)centerIndex, (short)slot, SeededIdTail);
    }

    private static ClassSession ClassSessionAt(Guid id, DateOnly date, int centerIndex, int slot)
    {
        int day = date.DayNumber;
        ClassType classType = ClassTypes[(day + slot) % ClassTypes.Length];
        DateTimeOffset startTime = DanishDate.At(date, new TimeOnly(17 + slot, 0)); // the same Danish hour all year (#1296)
        var details = new ClassSessionDetails(Centers[centerIndex].Id, classType.Id, Instructors[(day + slot) % Instructors.Length], ClassSessionDuration);
        return new ClassSession(id, new Capacity(20), startTime, details);
    }

    /// <summary>
    /// Fills a few class sessions with demo members when they are added (#1107): Center 1's second class session every third day,
    /// with a waitlist, and Center 2's second every fourth day, without one. Only when added, so a later run adds no seats, and
    /// the rule goes by the date, so every 4 weeks ahead have some. Only the second slot: the smoke and flow tests reserve the
    /// schedule's first class session, which starts in the first slot. Added without events: the demo members get no notifications.
    /// </summary>
    private static void FillWithDemoMembers(ClassSession classSession, DateOnly date, int centerIndex, int slot, TimeProvider clock)
    {
        if (slot != 1)
        {
            return;
        }

        if (centerIndex == 0 && date.DayNumber % 3 == 0)
        {
            int demoMember = TakeEverySeat(classSession, clock);
            for (int entry = 0; entry < DemoWaitlistEntries; entry++)
            {
                classSession.JoinWaitlist(DemoMemberId(demoMember + entry), clock);
            }
        }
        else if (centerIndex == 1 && date.DayNumber % 4 == 0)
        {
            TakeEverySeat(classSession, clock);
        }
    }

    // Reserves every free seat for demo members 0, 1, 2, ..., and says how many it took
    private static int TakeEverySeat(ClassSession classSession, TimeProvider clock)
    {
        int demoMember = 0;
        while (classSession.FreeSeats > 0 && classSession.Reserve(DemoMemberId(demoMember), clock) == ReservationResult.Made)
        {
            demoMember++;
        }

        return demoMember;
    }

    private static Guid DemoMemberId(int index)
    {
        return new Guid(index + 1, 0, 0, DemoMemberIdTail);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "MongoDB isn't ready, so the demo class sessions aren't loaded yet. Trying again in {Seconds} s")]
    private partial void LogMongoDbNotReady(Exception exception, double seconds);

    [LoggerMessage(Level = LogLevel.Error, Message = "The demo data wasn't loaded. The service runs without it")]
    private partial void LogSeedFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Loaded the demo centres and class types, and added {Count} demo class sessions")]
    private partial void LogSeeded(int count);
}
