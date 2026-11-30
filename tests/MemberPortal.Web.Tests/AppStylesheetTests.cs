using System.Text.RegularExpressions;

namespace MemberPortal.Web.Tests;

// The portal's look lives in one place, at the top of app.css (#811)
public sealed partial class AppStylesheetTests
{
    [Test]
    public void AppCss_DefinesTheSpacingSteps()
    {
        // Arrange
        string css = Root();

        // Act
        string[] steps = ["--space-1: 8px", "--space-2: 16px", "--space-3: 24px", "--space-4: 48px"];

        // Assert
        Assert.That(steps, Is.All.Matches<string>(step => css.Contains(step, StringComparison.Ordinal)));
    }

    [Test]
    public void AppCss_UsesTheSystemFont()
    {
        // Arrange
        string css = Root();

        // Act
        bool systemFont = css.Contains("-apple-system", StringComparison.Ordinal);

        // Assert
        Assert.That(systemFont, Is.True);
    }

    [Test]
    public void AppCss_HasNoHexColourOutsideTheRoot()
    {
        // Arrange
        string css = Stylesheet();

        // Act
        string rules = css[(css.IndexOf("\n}", css.IndexOf(":root", StringComparison.Ordinal), StringComparison.Ordinal) + 2)..];

        // Assert
        Assert.That(HexColour().Matches(rules).Select(match => match.Value), Is.Empty);
    }

    [Test]
    public void AppCss_LimitsTheContentColumn()
    {
        // Arrange
        string css = Stylesheet();

        // Act
        bool column = css.Contains("--content-width: 720px", StringComparison.Ordinal);

        // Assert
        Assert.That(column, Is.True);
    }

    [Test]
    public void AppCss_GivesEveryButtonTheControlHeight()
    {
        // Arrange: #811 asks for buttons at least 44 px tall, the small ones too
        string css = Stylesheet();

        // Act
        string[] heights = [.. ButtonMinHeight().Matches(css).Select(match => match.Groups["height"].Value.Trim())];

        // Assert
        Assert.That(heights, Is.Not.Empty.And.All.EqualTo("var(--control-height)"));
    }

    // The :root block, where the look is defined
    private static string Root()
    {
        string css = Stylesheet();
        int start = css.IndexOf(":root", StringComparison.Ordinal);
        return css[start..css.IndexOf("\n}", start, StringComparison.Ordinal)];
    }

    private static string Stylesheet()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "src", "MemberPortal.Web", "wwwroot", "app.css")))
        {
            directory = directory.Parent;
        }

        if (directory is null)
        {
            throw new FileNotFoundException("Found no src/MemberPortal.Web/wwwroot/app.css above the test directory.");
        }

        return File.ReadAllText(Path.Combine(directory.FullName, "src", "MemberPortal.Web", "wwwroot", "app.css"));
    }

    // min-height in a rule whose selector names a .btn class
    [GeneratedRegex("\\.btn[^{,]*\\{[^}]*min-height:(?<height>[^;]*);", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ButtonMinHeight();

    [GeneratedRegex("#[0-9a-fA-F]{3,8}\\b", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex HexColour();
}
