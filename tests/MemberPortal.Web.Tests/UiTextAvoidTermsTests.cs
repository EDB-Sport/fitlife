namespace MemberPortal.Web.Tests;

/// <summary>
/// The portal's Danish UI text uses no term from the glossary's Avoid column (#732). <see cref="AvoidTermCheck"/> reads
/// the column from <c>GLOSSARY.md</c> and scans the text a member sees in each <c>.razor</c> file and the strings in
/// each <c>*Texts.cs</c>.
/// </summary>
public sealed class UiTextAvoidTermsTests
{
    private static readonly string[] AllButTheGlossaryTerm = ["Fixture.razor:2: \"PT\"", "Fixture.razor:3: \"PT\""];

    [Test]
    public void AvoidTermCheck_ReadsTheAvoidColumnOfTheTermsTable()
    {
        // Arrange
        string glossary = File.ReadAllText(Path.Combine(AvoidTermCheck.RepositoryRoot(), "GLOSSARY.md"));

        // Act
        IReadOnlyList<string> terms = AvoidTermCheck.AvoidTerms(glossary);

        // Assert: Medlem's "Kunde" and "Customer", Booking's "Signup"; Booking's own name is not one (#1104)
        Assert.That(terms, Does.Contain("Kunde").And.Contain("Customer").And.Contain("Signup"));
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
    public void AvoidTermCheck_OnAnAvoidTermInsideAGlossaryTerm_FindsItEverywhereElse()
    {
        // Arrange: "PT" is avoided for Personlig træner, but "PT-forløb" is a glossary term of its own, also with an ending (#1331); "PT-hold" is not
        const string razor = "<h1>Mine PT-forløb, PT-forløbet</h1>\n<p>Din PT ringer.</p>\n<p>Et PT-hold.</p>\n";

        // Act
        IReadOnlyList<string> findings = AvoidTermCheck.Findings("Fixture.razor", razor, ["PT"], ["PT-forløb"]);

        // Assert
        Assert.That(findings, Is.EqualTo(AllButTheGlossaryTerm));
    }

    [Test]
    public void AvoidTermCheck_ReadsTheGlossarysOwnTerms()
    {
        // Arrange
        string glossary = File.ReadAllText(Path.Combine(AvoidTermCheck.RepositoryRoot(), "GLOSSARY.md"));

        // Act
        IReadOnlyList<string> terms = AvoidTermCheck.GlossaryTerms(glossary);

        // Assert
        Assert.That(terms, Does.Contain("PT-forløb").And.Contain("Medlem"));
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

    [TestCase("@if (x) { <p>Hver kunde</p> }")]
    [TestCase("else { <p>Hver kunde</p> }")]
    [TestCase("} else { <p>Hver kunde</p> }")]
    [TestCase("<p>Hej @(x ? \"Kunde\" : \"Medlem\")</p>")]
    [TestCase("@(x ? \"Kunde\" : \"Medlem\")")]
    public void AvoidTermCheck_OnTextNextToRazorCode_FindsTheTerm(string line)
    {
        // Arrange: markup on a line that starts with code, and a string an expression gives, are text a member sees (#879)
        string razor = $"<h1>Velkommen</h1>\n{line}\n";

        // Act
        IReadOnlyList<string> findings = AvoidTermCheck.Findings("Fixture.razor", razor, ["Kunde"]);

        // Assert
        Assert.That(findings, Has.Count.EqualTo(1).And.Contains("Fixture.razor:2: \"Kunde\""));
    }

    [Test]
    public void AvoidTermCheck_OnCodeOnARazorCodeLine_FindsNothing()
    {
        // Arrange: the code around the markup keeps its English names, also after a comparison's '<'
        const string razor = "@foreach (var customer in Customers) { <li>@customer.Name</li> }\n@if (count < customers.Length) { <p>Hej</p> }\n";

        // Act
        IReadOnlyList<string> findings = AvoidTermCheck.Findings("Fixture.razor", razor, ["Customer", "Customers"]);

        // Assert
        Assert.That(findings, Is.Empty);
    }

    [Test]
    public void AvoidTermCheck_OnACodeSample_FindsNothing()
    {
        // Arrange: a command shown as code is not UI text, and its names can't be renamed (#717): the Newman
        // collection's file name is account-registration, and Registration is an Avoid term for Indmeldelse
        const string razor = "<h1>Velkommen</h1>\n<pre><code>npx newman run tests/postman/mocks/account-registration.mock-tests.postman_collection.json</code></pre>\n";

        // Act
        IReadOnlyList<string> findings = AvoidTermCheck.Findings("Fixture.razor", razor, ["Registration"]);

        // Assert
        Assert.That(findings, Is.Empty);
    }

    [TestCase("<code>npx newman run account-registration.mock-tests.postman_collection.json # hver kunde</code>")]
    [TestCase("<pre><code>npx newman run tests/postman/mocks/account-registration.json # hver kunde</code></pre>")]
    [TestCase("<p>Rapporten fra <code>registration/newman/</code> gælder hver kunde.</p>")]
    [TestCase("<code class=\"cmd\">tools/registration.sh # hver kunde</code>")]
    public void AvoidTermCheck_OnProseInACodeSample_FindsTheTermAndSkipsThePath(string line)
    {
        // Arrange (#1020): only a path or a file name in a code element is skipped (it can't be renamed, #717); the other
        // words in it are read as UI text
        string razor = $"<h1>Velkommen</h1>\n{line}\n";

        // Act
        IReadOnlyList<string> findings = AvoidTermCheck.Findings("Fixture.razor", razor, ["Kunde", "Registration"]);

        // Assert
        Assert.That(findings, Has.Count.EqualTo(1).And.Contains("Fixture.razor:2: \"Kunde\""));
    }

    [TestCase("@\"Velkommen, kunde.\"")]
    [TestCase("$@\"Velkommen, {Name}, kunde.\"")]
    [TestCase("@$\"Velkommen, {Name}, kunde.\"")]
    public void AvoidTermCheck_OnAVerbatimStringInATextsClass_FindsTheTerm(string literal)
    {
        // Arrange (#879)
        string texts = $"public static class FixtureTexts\n{{\n    public static readonly string Welcome = {literal};\n}}\n";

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
