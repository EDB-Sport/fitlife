using System.Globalization;
using System.Reflection;
using System.Text.Json.Serialization;
using FitLife.Authentication;
using FitLife.Configuration;
using FitLife.Correlation;
using FitLife.Health;
using FitLife.Messaging;
using FitLife.OpenApi;
using MembershipService.Api;
using MembershipService.Application;
using MembershipService.Jobs;
using MembershipService.PaymentProvider;
using MembershipService.Repositories;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using NLog;
using NLog.Web;
using Scalar.AspNetCore;

try
{
    WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

    // Course rule #9: the secret/membership-svc secret from Vault (Vault:Address, Vault:Token), read through IConfiguration:
    // MongoDb:Password and Jwt:SigningKey
    await builder.Configuration.AddVaultAsync().ConfigureAwait(false);

    // Course rule #8: NLog → Loki, with the shared libs/nlog.config
    builder.Logging.ClearProviders();
    builder.Host.UseNLog();

    // The problem details' code and its values in the contract (#785)
    builder.Services.AddOpenApi(options => options.AddOperationTransformer<ProblemCodesTransformer>());
    builder.Services.AddHealthChecks();

    // The token from Identity, checked the same way in every service (#183)
    builder.Services.AddFitLifeJwtAuthentication();

    // Closed by default (#368): an endpoint needs a token unless it is marked AllowAnonymous()
    builder.Services.AddFitLifeAuthorization();

    // Statuses as names in the API ("Active"), not numbers
    builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

    builder.Services.AddSingleton(TimeProvider.System);
    builder.Services.AddMongoRepositories();
    builder.Services.AddOptions<MembershipFeeSettings>().BindConfiguration(MembershipFeeSettings.Section);
    builder.Services.AddPaymentProvider();
    // Integration events to RabbitMQ (#251). RabbitMq:Username and RabbitMq:Password come from Vault; nothing connects until
    // the first publish
    builder.Services.AddRabbitMq(builder.Configuration);
    builder.Services.AddEventPublisher();
    // Every event is saved with its membership and this job publishes it, so a RabbitMQ outage loses none (#1032)
    builder.Services.AddPendingEvents(builder.Configuration);
    builder.Services.AddScoped<MembershipFee>();
    builder.Services.AddScoped<JoinMembershipHandler>();
    builder.Services.AddScoped<EndStaffMembershipHandler>();
    builder.Services.AddScoped<PauseMembershipHandler>();
    builder.Services.AddScoped<EndPauseHandler>();
    builder.Services.AddScoped<CancelMembershipHandler>();
    builder.Services.AddScoped<WithdrawCancellationHandler>();
    builder.Services.AddScoped<PayMembershipHandler>();
    builder.Services.AddScoped<ChargeMonthlyFeeHandler>();
    builder.Services.AddProblemDetails();
    builder.Services.AddExceptionHandler<ConcurrentChangeExceptionHandler>(); // a refused save is 409 (#945)
    builder.Services.AddMonthlyCharge(builder.Configuration); // charges the monthly fee on the first day of a month, when enabled (#753)
    builder.Services.AddScoped<AnnouncePaymentDeadlinesHandler>();
    builder.Services.AddPaymentDeadline(builder.Configuration); // announces a membership Betaling mangler for 7 days, when enabled (#863)

    WebApplication app = builder.Build();

    // First, so every log line of the request carries its X-Correlation-ID
    app.UseMiddleware<CorrelationIdMiddleware>();
    app.UseMiddleware<RequestLogMiddleware>(); // one line per finished request, for Grafana's request panels (#976)
    // A refused save is 409 ConcurrentChange (#945); a malformed request keeps its 400; any other error is a problem-details 500
    app.UseExceptionHandler(new ExceptionHandlerOptions { StatusCodeSelector = ConcurrentChangeExceptionHandler.StatusCodeOf });

    // Course rule #7: the OpenAPI document and Scalar only in Development
    if (app.Environment.IsDevelopment())
    {
        app.MapOpenApi().AllowAnonymous();
        app.MapScalarApiReference().AllowAnonymous();
    }

    app.UseAuthentication();
    app.UseAuthorization();

    app.MapFitLifeHealthChecks(typeof(Program).Assembly).AllowAnonymous();

    // The liveness probe: no dependency checks, so a RabbitMQ outage never restarts the container (#303, #1032)
    app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = static _ => false }).AllowAnonymous();
    app.MapMemberEndpoints();
    app.MapMemberNameEndpoints();

    // A path with no endpoint answers 404, not 401: the fallback policy of AddFitLifeAuthorization() also covers
    // requests that match no endpoint, e.g. /openapi/v1.json outside Development (#440)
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
