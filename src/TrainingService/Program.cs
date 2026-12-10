using System.Globalization;
using System.Reflection;
using FitLife.Authentication;
using FitLife.Configuration;
using FitLife.Correlation;
using FitLife.Health;
using FitLife.OpenApi;
using Microsoft.AspNetCore.OpenApi;
using NLog;
using NLog.Web;
using Scalar.AspNetCore;
using TrainingService.Api;
using TrainingService.Application;
using TrainingService.Clients;
using TrainingService.Repositories;

try
{
    WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

    // Course rule #9: the secret/training-svc secret from Vault (Vault:Address, Vault:Token), read through IConfiguration,
    // with Jwt:SigningKey
    await builder.Configuration.AddVaultAsync().ConfigureAwait(false);

    // Course rule #8: NLog → Loki, with the shared libs/nlog.config
    builder.Logging.ClearProviders();
    builder.Host.UseNLog();

    builder.Services.AddControllers();
    builder.Services.AddProblemDetails();
    builder.Services.AddExceptionHandler<ConcurrentChangeExceptionHandler>(); // a refused save is 409

    // The bearer token in the document: the scheme, and a requirement on each endpoint with [Authorize], and the
    // problem details' code and its values
    builder.Services.AddOpenApi(options =>
    {
        options.AddFitLifeBearerSecurity();
        options.AddOperationTransformer<ProblemCodesTransformer>();
    });
    builder.Services.AddHealthChecks();

    // The token from Identity, checked the same way in every service (#183), and closed by default (#368)
    builder.Services.AddFitLifeJwtAuthentication();
    builder.Services.AddFitLifeAuthorization();
    builder.Services.AddSingleton(TimeProvider.System);

    // The service's own database (#1109); the features of the Træner og personlig træning milestone store their aggregates in it
    builder.Services.AddTrainingDatabase();

    // Who the member behind an account is, for the member's own Samtykke (#1112), as Booking and Notification ask
    builder.Services.AddMembershipClient();
    builder.Services.AddScoped<MyConsentsHandler>();
    builder.Services.AddScoped<ReadHealthDataHandler>();
    builder.Services.AddScoped<TrainingProgramsHandler>();
    builder.Services.AddScoped<TrainingSessionDataHandler>();

    WebApplication app = builder.Build();

    // First, so every log line of the request carries its X-Correlation-ID
    app.UseMiddleware<CorrelationIdMiddleware>();

    // Course rule #7: the OpenAPI document and Scalar only in Development
    if (app.Environment.IsDevelopment())
    {
        app.MapOpenApi().AllowAnonymous();
        app.MapScalarApiReference().AllowAnonymous();
    }

    app.UseExceptionHandler(); // an unexpected error is a problem-details 500, without the exception's text
    app.UseAuthentication();
    app.UseAuthorization();

    // The readiness probe, with the service's version (#716)
    app.MapFitLifeHealthChecks(typeof(Program).Assembly).AllowAnonymous();
    app.MapControllers();

    // A member's Samtykke to share helbredsdata with one trainer, and the log of who read them (#1112)
    app.MapConsentEndpoints();

    // A Træner's PT-forløb with a member, and its træningspas (#1331)
    app.MapTrainingProgramEndpoints();
    app.MapTrainingSessionDataEndpoints();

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
