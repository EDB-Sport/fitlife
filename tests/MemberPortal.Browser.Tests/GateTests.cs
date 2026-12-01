namespace MemberPortal.Browser.Tests;

/// <summary>
/// Proves the gate (#695): only <c>FITLIFE_BROWSER_TESTS=1</c> runs the browser flows, and every other value,
/// including no value at all, leaves them skipped. The test needs no browser and no stack, so a normal
/// <c>dotnet test -c Release</c> runs it while the flows are skipped.
/// </summary>
public sealed class GateTests
{
    /// <summary>Only the value <c>1</c> turns the browser tests on.</summary>
    /// <param name="value">The variable's value, or <c>null</c> when it is unset.</param>
    /// <param name="expected">Whether that value runs the flows.</param>
    [TestCase(null, false)]
    [TestCase("", false)]
    [TestCase("0", false)]
    [TestCase("true", false)]
    [TestCase("1", true)]
    public void IsOn_TheVariableValue_SaysWhetherTheBrowserTestsRun(string? value, bool expected)
    {
        Assert.That(BrowserTestGate.IsOn(value), Is.EqualTo(expected));
    }
}
