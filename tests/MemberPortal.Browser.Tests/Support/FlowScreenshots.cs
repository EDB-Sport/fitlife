using Microsoft.Playwright;

namespace MemberPortal.Browser.Tests.Support;

/// <summary>
/// The reserve-and-cancel flow's screenshots for the Pages site (#1379): at most 5, of the viewport, each right after an
/// <c>Expect</c> the flow already has, in <c>&lt;work directory&gt;/flow-screenshots/&lt;step&gt;-&lt;name&gt;.png</c>.
/// The browser-tests workflow uploads the folder as the artifact <c>browser-flow-screenshots</c> when the job passes,
/// and <c>tools/ci/reports-pages.sh</c> shows the screenshots in step order. The site is public, so a screenshot shows
/// only what the flow seeded itself.
/// </summary>
internal static class FlowScreenshots
{
    /// <summary>The most screenshots the flow takes.</summary>
    public const int MostSteps = 5;

    /// <summary>The file a step's screenshot goes to.</summary>
    /// <param name="workDirectory">NUnit's work directory, <c>TestResults/</c> in CI.</param>
    /// <param name="step">The step's number, 1 to <see cref="MostSteps"/>.</param>
    /// <param name="name">The step's name in kebab case, e.g. <c>mine-hold</c>.</param>
    /// <returns><c>&lt;work directory&gt;/flow-screenshots/&lt;step&gt;-&lt;name&gt;.png</c>.</returns>
    public static string PathOf(string workDirectory, int step, string name)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(step, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(step, MostSteps);
        return Path.Combine(workDirectory, "flow-screenshots", $"{step}-{name}.png");
    }

    /// <summary>Takes a screenshot of the page's viewport, not the full page, for one step of the flow.</summary>
    /// <param name="page">The flow's page.</param>
    /// <param name="step">The step's number, 1 to <see cref="MostSteps"/>.</param>
    /// <param name="name">The step's name in kebab case.</param>
    /// <returns>A task that completes when the file is written.</returns>
    public static async Task TakeAsync(IPage page, int step, string name)
    {
        string path = PathOf(TestContext.CurrentContext.WorkDirectory, step, name);
        await page.ScreenshotAsync(new() { Path = path, FullPage = false }).ConfigureAwait(false);
    }
}
