using Microsoft.Playwright;
using Microsoft.Playwright.NUnit;
using NUnit.Framework.Interfaces;

namespace MemberPortal.Browser.Tests.Flows;

/// <summary>
/// A flow that records a Playwright trace, and keeps it with a full-page screenshot when the flow fails (#764):
/// <c>trace.zip</c> and <c>screenshot.png</c> in <c>&lt;work directory&gt;/&lt;test name&gt;/</c>.
/// <c>tools/ci/browser-tests.sh</c> sets the work directory to <c>TestResults/</c>, and the browser-tests workflow uploads
/// both files. A passing flow keeps nothing. Open a trace with <c>pwsh bin/Release/net10.0/playwright.ps1 show-trace trace.zip</c>.
/// </summary>
public abstract class TracedPageTest : PageTest
{
    /// <summary>Starts the trace, after <see cref="PageTest"/> has opened the page.</summary>
    /// <returns>A task that completes when the trace records.</returns>
    [SetUp]
    public async Task StartTheTraceAsync()
    {
        await Context.Tracing.StartAsync(new() { Screenshots = true, Snapshots = true, Sources = true }).ConfigureAwait(false);
    }

    /// <summary>Keeps the trace and a screenshot of a failed flow, before <see cref="PageTest"/> closes the page.</summary>
    /// <returns>A task that completes when the files are written, or the trace is dropped.</returns>
    [TearDown]
    public async Task KeepTheTraceOfAFailedFlowAsync()
    {
        if (TestContext.CurrentContext.Result.Outcome.Status != TestStatus.Failed)
        {
            await Context.Tracing.StopAsync().ConfigureAwait(false);
            return;
        }

        string folder = Path.Combine(TestContext.CurrentContext.WorkDirectory, TestContext.CurrentContext.Test.Name);
        Directory.CreateDirectory(folder);
        await Page.ScreenshotAsync(new() { Path = Path.Combine(folder, "screenshot.png"), FullPage = true }).ConfigureAwait(false);
        await Context.Tracing.StopAsync(new() { Path = Path.Combine(folder, "trace.zip") }).ConfigureAwait(false);
        await TestContext.Out.WriteLineAsync($"The trace and a screenshot of the failed flow are in {folder}").ConfigureAwait(false);
    }
}
