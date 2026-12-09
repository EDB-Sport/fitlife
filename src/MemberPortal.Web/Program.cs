using System.Globalization;
using System.Reflection;
using FitLife.Correlation;
using FitLife.Health;
using MemberPortal.Web;
using MemberPortal.Web.Authentication;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Components;
using MemberPortal.Web.Components.Pages.Training;
using MemberPortal.Web.DevTools;
using NLog;
using NLog.Web;

try
{
    WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

    // Course rule #8: NLog → Loki, with the shared libs/nlog.config
    builder.Logging.ClearProviders();
    builder.Host.UseNLog();

    // The local compose stack sets this; Azure never does (#713, tools/ci/devtools-guard.sh). Read once.
    bool devToolsEnabled = builder.Configuration.GetValue<bool>("DevTools:Enabled");

    builder.Services.AddRazorComponents()
        .AddInteractiveServerComponents();

    builder.Services.AddHealthChecks();

    // The status page reads every service's /health (#714), RabbitMQ's queues (#715) and the feature status file
    // (#723), so only where that page runs
    if (devToolsEnabled)
    {
        builder.Services.AddServiceStatusReader();
        builder.Services.AddQueueStatusReader();
        builder.Services.AddFeatureStatusReader();
    }

    // Log-in with a token from Identity, kept in the authentication cookie (#206, ADR 003)
    builder.Services.AddPortalAuthentication();
    builder.Services.AddIdentityClient();

    // Becoming a member joins in Membership with the token (#209)
    builder.Services.AddMembershipClient();

    // Staff read a member's Notification delivery log (#740), and so does the status page, as the demo Træner (#722)
    builder.Services.AddNotificationClient();

    // The class schedule at /hold reads Booking without a log-in (#205)
    builder.Services.AddBookingClient();

    // A Træner's calendar of ledige tider (#1110)
    builder.Services.AddTrainingClient();

    WebApplication app = builder.Build();

    // Against clickjacking and MIME sniffing, on every answer including the 404s and the error page (#1036). Set
    // here, not in nginx or Caddy, so compose and Azure send the same headers. OnStarting, because the exception
    // handler clears the headers before it renders the error page.
    app.Use(async (context, next) =>
    {
        context.Response.OnStarting(() =>
        {
            IHeaderDictionary headers = context.Response.Headers;
            headers.ContentSecurityPolicy = "frame-ancestors 'none'";
            headers.XFrameOptions = "DENY";
            headers.XContentTypeOptions = "nosniff";
            headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
            return Task.CompletedTask;
        });

        await next(context).ConfigureAwait(false);
    });

    // DevTools:Enabled is set only by the local compose stack (#713). Before routing, because it picks the
    // endpoint: on, the front page is the status page; off, the status page's own route answers 404 under every
    // spelling (/status/, /STATUS, #839), so the dev page never runs in Azure. Routing is called explicitly to let
    // this run first.
    app.Use(async (context, next) =>
    {
        if (devToolsEnabled && context.Request.Path == PortalRoutes.FrontPage)
        {
            context.Request.Path = PortalRoutes.Status;
        }
        else if (!devToolsEnabled && context.Request.Path.StartsWithSegments(PortalRoutes.Status, StringComparison.OrdinalIgnoreCase))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        await next(context).ConfigureAwait(false);
    });
    app.UseRouting();

    // First after the dev rewrite, so every log line of the request carries its X-Correlation-ID
    app.UseMiddleware<CorrelationIdMiddleware>();

    if (!app.Environment.IsDevelopment())
    {
        app.UseExceptionHandler("/Error", createScopeForErrors: true);
        // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
        app.UseHsts();
    }

    app.UseHttpsRedirection();

    // UseAntiforgery stays after UseAuthentication and UseAuthorization
    app.UseAuthentication();
    app.UseAuthorization();
    app.UseAntiforgery();

    app.MapFitLifeHealthChecks(typeof(Program).Assembly);

    app.MapLogOut();

    // The member's page moved to /mine-hold (#1104): the old address redirects, query string and all, so old links and
    // bookmarks keep working. The page itself no longer answers the old address, so the two can't both match it.
    // The member's file of all their træningsdata and helbredsdata (#1114)
    app.MapMyTrainingDataExport();

    app.MapGet(PortalRoutes.MyHoldBefore, (HttpContext context) => Results.LocalRedirect(PortalRoutes.MyHold + context.Request.QueryString.Value));

    // The smoke collection's report that `docker compose run --rm newman` writes (#724). Under /status, so the
    // DevTools guard above answers 404 for it where the setting is off
    if (devToolsEnabled)
    {
        app.MapGet(PortalRoutes.NewmanReport, NewmanReport.Serve);
    }

    app.MapStaticAssets();
    // Blazor's own frame-ancestors 'self' is off: the headers above set frame-ancestors 'none' (#1036)
    app.MapRazorComponents<App>()
        .AddInteractiveServerRenderMode(options => options.ContentSecurityFrameAncestorsPolicy = null);

    // The startup line: which UI and which release is running (the version is also a Loki label)
    if (app.Logger.IsEnabled(Microsoft.Extensions.Logging.LogLevel.Information))
    {
        string? version = typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        app.Logger.LogInformation("Starting {Service} {Version}", app.Environment.ApplicationName, version);
    }

    await app.RunAsync().ConfigureAwait(false);
}
catch (Exception exception) when (exception is not HostAbortedException) // WebApplicationFactory stops the host with HostAbortedException
{
    // Log it, and exit with 1 so Docker and Azure see that the UI failed
    LogManager.GetCurrentClassLogger().Fatal(exception, CultureInfo.InvariantCulture, "The member portal stopped because of an exception");
    Environment.ExitCode = 1;
}
finally
{
    LogManager.Shutdown();
}

/// <summary>
/// Entry point for MemberPortal.Web.
/// </summary>
public partial class Program
{
    /// <summary>
    /// Initializes a new instance of the <see cref="Program"/> class.
    /// </summary>
    protected Program() { }
}
