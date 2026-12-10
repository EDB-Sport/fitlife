using System.Globalization;
using System.Reflection;
using BookingService.Api;
using BookingService.Application;
using BookingService.Clients;
using BookingService.Jobs;
using BookingService.Repositories;
using BookingService.Seed;
using FitLife.Authentication;
using FitLife.Configuration;
using FitLife.Correlation;
using FitLife.Health;
using FitLife.Messaging;
using FitLife.Messaging.Events;
using FitLife.OpenApi;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.OpenApi;
using NLog;
using NLog.Web;
using Scalar.AspNetCore;

try
{
    WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

    // Course rule #9: the secret/booking-svc secret from Vault (Vault:Address, Vault:Token), read through IConfiguration
    await builder.Configuration.AddVaultAsync().ConfigureAwait(false);

    // Course rule #8: NLog → Loki, with the shared libs/nlog.config
    builder.Logging.ClearProviders();
    builder.Host.UseNLog();

    // The bearer token in the document: the scheme, and a requirement on each endpoint with [Authorize] (#369, #668) and
    // the problem details' code and its values (#785)
    builder.Services.AddOpenApi(options =>
    {
        options.AddFitLifeBearerSecurity();
        options.AddOperationTransformer<ProblemCodesTransformer>();
    });
    builder.Services.AddHealthChecks();
    builder.Services.AddControllers();
    builder.Services.AddProblemDetails();
    builder.Services.AddExceptionHandler<ConcurrentChangeExceptionHandler>(); // a refused save is 409 (#245)
    builder.Services.AddSingleton(TimeProvider.System);
    builder.Services.AddRepositories();
    builder.Services.AddScoped<GetClassSessionsQueryHandler>(); // the class schedule (#254)
    builder.Services.AddScoped<GetClassSessionQueryHandler>(); // one class session, for the MCP server's confirmation (#1293)
    builder.Services.AddScoped<ScheduleClassSessionCommandHandler>(); // Træner or Admin (#238)
    // Booking's events to RabbitMQ (#192, #242): saved with the class session, published by the job, so a RabbitMQ outage
    // loses none (#980). RabbitMq:Username and RabbitMq:Password come from Vault; nothing connects until the first publish
    builder.Services.AddRabbitMq(builder.Configuration);
    builder.Services.AddEventPublisher();
    builder.Services.AddPendingEvents(builder.Configuration);
    // MembershipPaused from Membership frees the member's seats inside the pause period (#243)
    builder.Services.AddScoped<IEventSubscriber<MembershipPaused>, MembershipPausedSubscriber>();
    builder.Services.AddEventConsumer<MembershipPaused>("booking");
    // MembershipCancelled frees the member's seats after the last training day (#244)
    builder.Services.AddScoped<IEventSubscriber<MembershipCancelled>, MembershipCancelledSubscriber>();
    builder.Services.AddEventConsumer<MembershipCancelled>("booking");
    // MembershipCancellationWithdrawn: the cancellation is taken back, so the seats after the last training day stay (#1290)
    builder.Services.AddScoped<IEventSubscriber<MembershipCancellationWithdrawn>, MembershipCancellationWithdrawnSubscriber>();
    builder.Services.AddEventConsumer<MembershipCancellationWithdrawn>("booking");
    // PaymentDeadlinePassed from Membership frees the member's seats on every class session that hasn't started (#864)
    builder.Services.AddScoped<IEventSubscriber<PaymentDeadlinePassed>, PaymentDeadlinePassedSubscriber>();
    builder.Services.AddEventConsumer<PaymentDeadlinePassed>("booking");
    builder.Services.AddScoped<CancelClassSessionCommandHandler>(); // Træner or Admin (#239)
    builder.Services.AddScoped<ChangeClassSessionStartCommandHandler>(); // Træner or Admin (#241)
    builder.Services.AddScoped<ChangeClassSessionCapacityCommandHandler>(); // Træner or Admin (#1029)
    builder.Services.AddScoped<GetParticipantsQueryHandler>(); // Træner or Admin (#1024)
    builder.Services.AddScoped<GetOtherMembersQueryHandler>(); // a Medlem with a reservation (#1145)
    builder.Services.AddScoped<GetMyClassSessionsQueryHandler>(); // the Træner's own (#1143)
    builder.Services.AddWaitlistClosing(builder.Configuration); // closes each waitlist 2 hours before start, when enabled (#314)
    builder.Services.AddScoped<EndCancelledMembershipsHandler>(); // frees the seats after a cancelled membership has ended (#913)
    builder.Services.AddMembershipEnd(builder.Configuration); // runs it once an hour, when enabled (#913)

    if (builder.Configuration.GetValue<bool>("Seed:Enabled"))
    {
        // The seed runs in the background; /health is unhealthy until it has finished (#255)
        builder.Services.AddSingleton<ClassSessionSeedStatus>();
        builder.Services.AddHostedService<ClassSessionSeeder>();
        builder.Services.AddHealthChecks().AddCheck<ClassSessionSeedHealthCheck>("demo-data");
    }

    // Who the member behind an account is, from Membership (#256). The reservation endpoints use it (#260)
    builder.Services.AddMembershipClient();
    builder.Services.AddScoped<ReserveSeatCommandHandler>();
    builder.Services.AddScoped<CancelReservationCommandHandler>();
    builder.Services.AddScoped<JoinWaitlistCommandHandler>(); // Medlem with an active membership (#263)
    builder.Services.AddScoped<LeaveWaitlistCommandHandler>(); // Medlem; an inactive membership may still leave (#264)
    builder.Services.AddScoped<GetMyReservationsQueryHandler>(); // Medlem: the own reservations and waitlist entries (#265)

    // The member's token (#183, #260), closed by default (#369): an endpoint needs a token unless it allows anonymous calls.
    // Reserving, cancelling, joining and leaving the waitlist need the role Medlem, scheduling and cancelling a class session
    // Træner or Admin (#238, #239); reading the class schedule and /health stay open
    builder.Services.AddFitLifeJwtAuthentication();
    builder.Services.AddFitLifeAuthorization();

    WebApplication app = builder.Build();

    // First, so every log line of the request carries its X-Correlation-ID
    app.UseMiddleware<CorrelationIdMiddleware>();
    app.UseMiddleware<RequestLogMiddleware>(); // one line per finished request, for Grafana's request panels (#976)

    // Course rule #7: the OpenAPI document and Scalar only in Development
    if (app.Environment.IsDevelopment())
    {
        app.MapOpenApi().AllowAnonymous();
        app.MapScalarApiReference().AllowAnonymous();
    }

    app.UseExceptionHandler(); // an unexpected error is a problem-details 500, without the exception's text
    app.UseAuthentication();
    app.UseAuthorization();
    app.MapFitLifeHealthChecks(typeof(Program).Assembly).AllowAnonymous();

    // The liveness probe: no dependency checks, so a RabbitMQ outage never restarts the container (#303, #243)
    app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = static _ => false }).AllowAnonymous();
    app.MapControllers();

    // A path with no endpoint answers 404, not 401 (#440)
    app.MapFitLifeNotFoundFallback();

    // The startup line: which service and which release is running (the version is also a Loki label)
    if (app.Logger.IsEnabled(Microsoft.Extensions.Logging.LogLevel.Information))
    {
        string? version = typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        app.Logger.LogInformation("Starting {Service} {Version}", app.Environment.ApplicationName, version);
    }

    await app.RunAsync().ConfigureAwait(false);
}
catch (Exception exception) when (exception is not HostAbortedException) // WebApplicationFactory stops the host with HostAbortedException
{
    // Log it, and exit with 1 so Docker and Azure see that the service failed
    LogManager.GetCurrentClassLogger().Fatal(exception, CultureInfo.InvariantCulture, "The service stopped because of an exception");
    Environment.ExitCode = 1;
}
finally
{
    LogManager.Shutdown();
}

/// <summary>The entry point. Public so the integration tests can start the app with WebApplicationFactory.</summary>
public partial class Program
{
    /// <summary>Only the top-level statements create the app.</summary>
    protected Program() { }
}
