using Microsoft.Extensions.Configuration;

namespace MemberPortal.Browser.Tests;

/// <summary>
/// The browser tests' gate and address (#695). The flows run only when <c>FITLIFE_BROWSER_TESTS=1</c>, so
/// <c>dotnet test -c Release</c> and <c>tools/dev/check.sh</c> need no browser and no stack, and against
/// <c>FITLIFE_BASE_URL</c>, the gateway of the compose stack by default. The settings are read the way the other
/// test projects read theirs, because BannedSymbols bans <c>Environment.GetEnvironmentVariable</c> in favour of
/// <c>IConfiguration</c>; the project gets its environment-variables provider from the ASP.NET Core shared
/// framework, so the gate needs no extra package.
/// </summary>
public static class BrowserTestGate
{
    /// <summary>The variable that turns the browser tests on.</summary>
    public const string VariableName = "FITLIFE_BROWSER_TESTS";

    private static readonly IConfiguration Environment = new ConfigurationBuilder().AddEnvironmentVariables().Build();

    /// <summary>The portal through the gateway: <c>FITLIFE_BASE_URL</c>, or the compose stack's default.</summary>
    public static Uri BaseAddress { get; } = new(Environment["FITLIFE_BASE_URL"] ?? "http://localhost:8080", UriKind.Absolute);

    /// <summary>The value of a variable the flows read, or <c>null</c> when it is unset.</summary>
    /// <param name="name">The variable's name.</param>
    /// <returns>Its value.</returns>
    public static string? Value(string name)
    {
        return Environment[name];
    }

    /// <summary>Whether the value turns the browser tests on: only <c>1</c> does (#695).</summary>
    /// <param name="value">The variable's value, or <c>null</c> when it is unset.</param>
    /// <returns><c>true</c> only for <c>1</c>.</returns>
    public static bool IsOn(string? value)
    {
        return string.Equals(value, "1", StringComparison.Ordinal);
    }
}
