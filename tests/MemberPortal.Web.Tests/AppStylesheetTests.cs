using System.Text.RegularExpressions;

namespace MemberPortal.Web.Tests;

// The portal's look lives in one place, at the top of app.css (#811), now design v3 "Studio, rolig"
public sealed partial class AppStylesheetTests
{
    private static readonly string[] TopBarBreakpoint = ["900px"];

    private static readonly string[] BelowTopBarBreakpoint = ["899px"];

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
    public void AppCss_DefinesTheV3Colours()
    {
        // Arrange: design v3 "Studio, rolig", chosen by the group on 2026-12-01
        string css = Root();

        // Act
        string[] colours = ["#F3F2EE", "#FFFFFF", "#E2E0DA", "#151517", "#66655F", "#E9E7E1", "#2B4BF2", "#E3E8FD", "#8F8D86"];

        // Assert
        Assert.That(colours, Is.All.Matches<string>(colour => css.Contains(colour, StringComparison.OrdinalIgnoreCase)));
    }

    [Test]
    public void AppCss_UsesTheThreeV3Fonts()
    {
        // Arrange: headings, body text, and times and labels
        string css = Root();

        // Act
        string[] fonts = ["\"Bricolage Grotesque\"", "\"Instrument Sans\"", "\"Azeret Mono\""];

        // Assert
        Assert.That(fonts, Is.All.Matches<string>(font => css.Contains(font, StringComparison.Ordinal)));
    }

    [Test]
    public void AppCss_LoadsEveryFontFromWwwroot()
    {
        // Arrange: the fonts are bundled, so no page calls Google Fonts
        string css = Stylesheet();

        // Act
        string[] files = [.. FontFile().Matches(css).Select(match => match.Groups["file"].Value)];

        // Assert
        Assert.That(files, Has.Length.EqualTo(3).And.All.Matches<string>(file => File.Exists(Path.Combine(Wwwroot(), file))));
        Assert.That(css, Does.Not.Contain("googleapis"));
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
        bool column = css.Contains("--content-width: 1080px", StringComparison.Ordinal);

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

    [Test]
    public void AppCss_LeavesRoomForTheSelectArrowAfterTheSharedPadding()
    {
        // Arrange: the shared padding of .form-control and .form-select took Bootstrap's room for the arrow, so the arrow
        // sat on top of "Alle holdtyper" (#1103)
        string css = Stylesheet();
        int shared = css.IndexOf(".form-control, .form-select {", StringComparison.Ordinal);

        // Act
        Match select = SelectPaddingRight().Match(css, shared);

        // Assert
        Assert.That(shared, Is.Not.EqualTo(-1), "Found no shared rule for .form-control and .form-select.");
        Assert.That(select.Success, Is.True, "No .form-select rule after the shared one sets padding-right.");
        Assert.That(select.Groups["padding"].Value.Trim(), Is.EqualTo("var(--select-arrow-room)"));
        Assert.That(Root(), Does.Contain("--select-arrow-room: 40px"));
    }

    [TestCase("chip-waitlist")]
    [TestCase("chip-full")]
    public void AppCss_GivesTheWaitlistAndFullChipsTheEdgeColour(string chip)
    {
        // Arrange: #971 asks for the waitlist and full class chips with an edge in #8F8D86, --fitlife-edge
        string css = Stylesheet();

        // Act
        string[] edges = [.. ChipBorderColour().Matches(css).Where(match => string.Equals(match.Groups["chip"].Value, chip, StringComparison.Ordinal)).Select(match => match.Groups["colour"].Value.Trim())];

        // Assert
        Assert.That(string.Join(" | ", edges), Is.EqualTo("var(--fitlife-edge)"));
    }

    [TestCase("MainLayout.razor.css")]
    [TestCase("NavMenu.razor.css")]
    public void LayoutCss_TurnsTheSidebarIntoATopBarBelow900px(string file)
    {
        // Arrange: v3 is drawn at 1440 px only; below about 900 px the sidebar is a top bar with the same links
        string css = File.ReadAllText(Path.Combine(Wwwroot(), "..", "Components", "Layout", file));

        // Act
        string[] widths = MediaMinWidth().Matches(css).Select(match => match.Groups["width"].Value).Distinct(StringComparer.Ordinal).ToArray();

        // Assert
        Assert.That(widths, Is.EqualTo(TopBarBreakpoint));
    }

    [TestCase("ClassSchedule.razor.css")]
    [TestCase("ClassSessionRow.razor.css")]
    public void ScheduleCss_StacksEachRowBelow900px(string file)
    {
        // Arrange: at phone width a row of the class schedule must fit the screen (#972), at the top bar's breakpoint
        string css = File.ReadAllText(Path.Combine(Wwwroot(), "..", "Components", "Pages", "Booking", file));

        // Act
        string[] widths = MediaMaxWidth().Matches(css).Select(match => match.Groups["width"].Value).Distinct(StringComparer.Ordinal).ToArray();

        // Assert
        Assert.That(widths, Is.EqualTo(BelowTopBarBreakpoint));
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
        return File.ReadAllText(Path.Combine(Wwwroot(), "app.css"));
    }

    private static string Wwwroot()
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

        return Path.Combine(directory.FullName, "src", "MemberPortal.Web", "wwwroot");
    }

    // min-height in a rule whose selector names a .btn class
    [GeneratedRegex("\\.btn[^{,]*\\{[^}]*min-height:(?<height>[^;]*);", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ButtonMinHeight();

    // border-color in the rule for one chip class: .<chip> { ... border-color: <colour>; }
    [GeneratedRegex("\\.(?<chip>chip-[a-z]+)\\s*\\{[^}]*border-color:(?<colour>[^;]*);", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ChipBorderColour();

    // padding-right in a rule for .form-select alone: .form-select { ... padding-right: <padding>; }
    [GeneratedRegex("\\n\\.form-select\\s*\\{[^}]*padding-right:(?<padding>[^;]*);", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex SelectPaddingRight();

    // A @font-face source: url("fonts/<file>.woff2")
    [GeneratedRegex("url\\(\"(?<file>fonts/[^\"]+\\.woff2)\"\\)", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex FontFile();

    // The width in @media (min-width: <width>)
    [GeneratedRegex("@media \\(min-width: (?<width>[^)]+)\\)", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex MediaMinWidth();

    // The width in @media (max-width: <width>)
    [GeneratedRegex("@media \\(max-width: (?<width>[^)]+)\\)", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex MediaMaxWidth();

    [GeneratedRegex("#[0-9a-fA-F]{3,8}\\b", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex HexColour();
}
