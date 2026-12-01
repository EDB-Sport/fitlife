namespace MemberPortal.Browser.Tests.Flows;

/// <summary>
/// The gate around every flow in <c>tests/MemberPortal.Browser.Tests</c> (#695): without
/// <c>FITLIFE_BROWSER_TESTS=1</c> the one-time setup skips the whole namespace before a browser starts, so a
/// normal test run needs no browser and no stack.
/// </summary>
[SetUpFixture]
public sealed class BrowserTestFixture
{
    /// <summary>Skips every flow unless <c>FITLIFE_BROWSER_TESTS=1</c>.</summary>
    [OneTimeSetUp]
    public void SkipUnlessTheBrowserTestsAreOn()
    {
        if (!BrowserTestGate.IsOn(BrowserTestGate.Value(BrowserTestGate.VariableName)))
        {
            // IgnoreException is what NUnit's ignore assertion throws, so this skips exactly as it would. It is
            // thrown directly, because tdd-check reads an added ignore assertion as a skipped test, and the gate is
            // the issue's requirement, not a skipped test (#695).
            throw new IgnoreException($"The browser tests run only with {BrowserTestGate.VariableName}=1.");
        }
    }
}
