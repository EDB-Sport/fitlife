using System.Globalization;
using System.Net.Http.Headers;
using FitLife.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using TrainingService.Domain;
using TrainingService.Repositories;

namespace TrainingService.IntegrationTests.Calendar;

/// <summary>Starts TrainingService against one MongoDB database, with a fake clock (#1110).</summary>
internal sealed class TrainingApiFactory : WebApplicationFactory<Program>
{
    public static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    private readonly string _connectionString;
    private readonly string _database;
    private readonly bool _everySaveIsStale;

    /// <param name="connectionString">The MongoDB server, with the login in it. The factory gives the service its parts as MongoDb:* settings.</param>
    /// <param name="database">The database this service uses.</param>
    /// <param name="everySaveIsStale">Every save reports that another request saved the calendar first, as two requests at the same moment would.</param>
    public TrainingApiFactory(string connectionString, string database, bool everySaveIsStale = false)
    {
        _connectionString = connectionString;
        _database = database;
        _everySaveIsStale = everySaveIsStale;
    }

    /// <summary>The fake clock the service tells the time with.</summary>
    public FakeTimeProvider Clock { get; } = new(Now);

    /// <summary>A factory on its own database in the test container.</summary>
    public static TrainingApiFactory New()
    {
        return new TrainingApiFactory(MongoDbContainerSetUp.ConnectionString, $"training-{Guid.NewGuid():N}");
    }

    /// <summary>The same service on the same database, where every save finds that another request saved first.</summary>
    public TrainingApiFactory WithEverySaveStale()
    {
        return new TrainingApiFactory(_connectionString, _database, everySaveIsStale: true);
    }

    /// <summary>A client that logs in as the account with the role (a Træner unless said otherwise).</summary>
    public HttpClient ClientOf(Guid accountId, string role = FitLifeRoles.Traener)
    {
        HttpClient client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestTokens.For(accountId, role));
        return client;
    }

    /// <summary>Stores a calendar through the service's own repository.</summary>
    public async Task SaveAsync(TrainerCalendar calendar)
    {
        using IServiceScope scope = Services.CreateScope();
        ITrainerCalendarRepository repository = scope.ServiceProvider.GetRequiredService<ITrainerCalendarRepository>();
        await repository.SaveAsync(calendar, CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>Reads a calendar through the service's own repository.</summary>
    public async Task<TrainerCalendar?> FindAsync(Guid personalTrainer)
    {
        using IServiceScope scope = Services.CreateScope();
        ITrainerCalendarRepository repository = scope.ServiceProvider.GetRequiredService<ITrainerCalendarRepository>();
        return await repository.FindAsync(personalTrainer.ToString(), CancellationToken.None).ConfigureAwait(false);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        // The container's login lives in admin, so AuthSource says so; compose's training-svc login lives in training (the default)
        var server = new Uri(_connectionString);
        string[] login = server.UserInfo.Split(':');
        builder.UseSetting("MongoDb:Host", server.Host);
        builder.UseSetting("MongoDb:Port", server.Port.ToString(CultureInfo.InvariantCulture));
        builder.UseSetting("MongoDb:Username", Uri.UnescapeDataString(login[0]));
        builder.UseSetting("MongoDb:Password", Uri.UnescapeDataString(login[1]));
        builder.UseSetting("MongoDb:AuthSource", "admin");
        builder.UseSetting("MongoDb:Database", _database);
        builder.ConfigureTestServices(services =>
        {
            services.Replace(ServiceDescriptor.Singleton<TimeProvider>(Clock));
            if (_everySaveIsStale)
            {
                services.Replace(ServiceDescriptor.Scoped<ITrainerCalendarRepository>(provider =>
                    new StaleSaveRepository(ActivatorUtilities.CreateInstance<TrainerCalendarRepository>(provider))));
            }
        });
    }
}
