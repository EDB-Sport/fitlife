namespace MemberPortal.Web.Tests;

/// <summary>
/// The portal's Danish UI text uses no term from the glossary's Avoid column (#732). <see cref="AvoidTermCheck"/> reads
/// the column from <c>GLOSSARY.md</c> and scans the text a member sees in each <c>.razor</c> file and the strings in
/// each <c>*Texts.cs</c>.
/// </summary>
public sealed class UiTextAvoidTermsTests
{
    [Test]
    public void AvoidTermCheck_ReadsTheAvoidColumnOfTheTermsTable()
    {
        // Arrange
        string glossary = File.ReadAllText(Path.Combine(AvoidTermCheck.RepositoryRoot(), "GLOSSARY.md"));

        // Act
        IReadOnlyList<string> terms = AvoidTermCheck.AvoidTerms(glossary);

        // Assert: Medlem's "Kunde" and "Customer", Booking's "Tilmelding"; Booking's own name is not one
        Assert.That(terms, Does.Contain("Kunde").And.Contain("Customer").And.Contain("Tilmelding"));
        Assert.That(terms, Does.Not.Contain("Booking"));
    }

    [Test]
    public void AvoidTermCheck_OnARazorWithAnAvoidTerm_NamesTheFileTheLineAndTheTerm()
    {
        // Arrange
        const string razor = "@page \"/fixture\"\n<h1>Velkommen</h1>\n<p>Hver kunde kan booke et hold.</p>\n";

        // Act
        IReadOnlyList<string> findings = AvoidTermCheck.Findings("Fixture.razor", razor, ["Kunde", "Customer"]);

        // Assert
        Assert.That(findings, Has.Count.EqualTo(1).And.Contains("Fixture.razor:3: \"Kunde\""));
    }

    [Test]
    public void AvoidTermCheck_OnACleanRazor_FindsNothing()
    {
        // Arrange: markup and code may use English names; only the text a member sees counts
        const string razor = "@page \"/fixture\"\n<h1 class=\"customer\">Velkommen</h1>\n<FormField Label=\"Medlem\" For=\"() => Fields.Customer\" />\n<p>Hvert medlem kan booke et hold.</p>\n";

        // Act
        IReadOnlyList<string> findings = AvoidTermCheck.Findings("Fixture.razor", razor, ["Kunde", "Customer"]);

        // Assert
        Assert.That(findings, Is.Empty);
    }

    [Test]
    public void AvoidTermCheck_OnATextsClass_ChecksItsStrings()
    {
        // Arrange
        const string texts = "public static class FixtureTexts\n{\n    public const string Welcome = \"Velkommen, kunde.\";\n}\n";

        // Act
        IReadOnlyList<string> findings = AvoidTermCheck.Findings("FixtureTexts.cs", texts, ["Kunde"]);

        // Assert
        Assert.That(findings, Has.Count.EqualTo(1).And.Contains("FixtureTexts.cs:3: \"Kunde\""));
    }

    [Test]
    public void PortalTexts_UseNoAvoidTerm()
    {
        // Act
        IReadOnlyList<string> findings = AvoidTermCheck.PortalFindings();

        // Assert
        Assert.That(findings, Is.Empty, "A glossary Avoid term in the portal's UI text; use the glossary's Term instead.");
    }
}
