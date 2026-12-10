namespace MemberPortal.Browser.Tests.Support;

/// <summary>
/// Where the reserve-and-cancel flow puts its screenshots (#1379): <c>&lt;work directory&gt;/flow-screenshots/</c>, with
/// the step number and name in the file name, so the Pages site shows them in order. Runs in every test run, without a
/// browser.
/// </summary>
public sealed class FlowScreenshotsTests
{
    [Test]
    public void PathOf_AStep_IsInFlowScreenshotsOfTheWorkDirectory()
    {
        // Arrange
        string workDirectory = Path.Combine("work", "TestResults");

        // Act
        string path = FlowScreenshots.PathOf(workDirectory, 3, "booked");

        // Assert
        Assert.That(Path.GetDirectoryName(path), Is.EqualTo(Path.Combine(workDirectory, "flow-screenshots")));
    }

    [Test]
    public void PathOf_AStep_NamesTheStepNumberAndName()
    {
        // Arrange
        const int step = 4;

        // Act
        string path = FlowScreenshots.PathOf("work", step, "mine-hold");

        // Assert
        Assert.That(Path.GetFileName(path), Is.EqualTo("4-mine-hold.png"));
    }

    [TestCase(0)]
    [TestCase(6)]
    public void PathOf_AStepOutsideOneToFive_Throws(int step)
    {
        // Arrange
        const string workDirectory = "work";

        // Act
        TestDelegate pathOf = () => FlowScreenshots.PathOf(workDirectory, step, "booked");

        // Assert
        Assert.That(pathOf, Throws.TypeOf<ArgumentOutOfRangeException>());
    }
}
