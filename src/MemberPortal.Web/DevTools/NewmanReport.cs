namespace MemberPortal.Web.DevTools;

/// <summary>
/// The smoke collection's HTML report, which <c>docker compose run --rm newman</c> writes to <c>status/newman/</c>
/// on the host (#724). The local stack mounts <c>status/</c> into the portal read-only; the status page links the
/// report once it exists, and <see cref="PortalRoutes.NewmanReport"/> serves it. A browser can't run Newman, hence
/// a command and a report.
/// </summary>
public static class NewmanReport
{
    /// <summary>The setting with the report's path in the portal's container (TEAM010: no path literal).</summary>
    public const string PathConfigurationKey = "DevTools:NewmanReportPath";

    /// <summary>Whether the report has been written.</summary>
    /// <param name="configuration">Holds the report's path under <see cref="PathConfigurationKey"/>.</param>
    /// <returns>True when the setting names a file that exists.</returns>
    public static bool Exists(IConfiguration configuration)
    {
        return ExistingPath(configuration) is not null;
    }

    /// <summary>The report as an HTML page, or 404 before Newman has run.</summary>
    /// <param name="configuration">Holds the report's path under <see cref="PathConfigurationKey"/>.</param>
    /// <returns>The file, or 404.</returns>
    public static IResult Serve(IConfiguration configuration)
    {
        if (ExistingPath(configuration) is not { } path)
        {
            return Results.NotFound();
        }

        return Results.File(Path.GetFullPath(path), "text/html");
    }

    private static string? ExistingPath(IConfiguration configuration)
    {
        string? path = configuration[PathConfigurationKey];
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return null;
        }

        return path;
    }
}
