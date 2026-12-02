using System.Text.Json;

namespace MemberPortal.Web.Tests;

/// <summary>A rejection's <c>code</c> becomes one plain Danish sentence; anything else the generic one (#207).</summary>
public sealed class ErrorSentencesTests
{
    [TestCase("ClassSessionFull", "Holdet er fuldt. Du kan skrive dig på ventelisten.")]
    [TestCase("MemberAlreadyHasReservation", "Du har allerede en plads på holdet.")]
    [TestCase("MembershipNotActive", "Dit medlemskab er ikke aktivt.")]
    [TestCase("MembershipUnavailable", "Vi kan ikke tjekke dit medlemskab lige nu. Prøv igen om lidt.")]
    [TestCase("ClassSessionNotFound", "Holdet findes ikke længere.")]
    [TestCase("ClassSessionStarted", "Holdet er startet.")]
    [TestCase("TooFarAhead", "Du kan tidligst booke 4 uger før holdet starter.")]
    [TestCase("ClassSessionCancelled", "Holdet er aflyst.")]
    [TestCase("WaitlistClosed", "Ventelisten lukker 2 timer før start.")]
    [TestCase("ClassSessionNotFull", "Der er en ledig plads. Book den i stedet.")]
    [TestCase("MemberAlreadyOnWaitlist", "Du står allerede på ventelisten.")]
    [TestCase("ConcurrentChange", "Holdet blev ændret imens. Prøv igen.")]
    public void ErrorSentences_ForEachBookingCode_GivesItsSentence(string code, string sentence)
    {
        // Act
        string shown = ErrorSentences.ForCode(code);

        // Assert
        Assert.That(shown, Is.EqualTo(sentence));
    }

    [TestCase("NoSuchCode")]
    [TestCase("classsessionfull")]
    [TestCase("")]
    [TestCase(null)]
    public void ErrorSentences_ForAnUnknownCode_GivesTheGenericSentence(string? code)
    {
        // Act
        string shown = ErrorSentences.ForCode(code);

        // Assert
        Assert.That(shown, Is.EqualTo("Det lykkedes ikke. Prøv igen om lidt."));
    }

    [Test]
    public void ErrorSentences_ForPaymentInProgress_GivesItsOwnSentence()
    {
        // Act: Membership's 409 while another payment of the fee is being charged (#946)
        string shown = ErrorSentences.ForCode("PaymentInProgress");

        // Assert
        Assert.That(shown, Is.EqualTo("Din betaling er allerede i gang. Vent et øjeblik, og se så om den er gået igennem."));
    }

    [Test]
    public void ErrorSentences_ForEveryConflictCodeMembershipAnswers_GivesItsOwnSentence()
    {
        // Arrange: the codes in Membership's committed contract, which the service's ProblemCodesAttribute fills
        IReadOnlyList<string> codes = MembershipConflictCodes();
        Assert.That(codes, Does.Contain("PaymentInProgress"), "Membership's contract lists no 409 codes.");

        // Act
        string[] generic = [.. codes.Where(code => string.Equals(ErrorSentences.ForCode(code), ErrorSentences.Generic, StringComparison.Ordinal))];

        // Assert: a new code fails here until ErrorSentences has its sentence
        Assert.That(generic, Is.Empty, "A 409 code Membership answers has no sentence in ErrorSentences.");
    }

    // Every 409 code in the committed contracts/openapi/membershipservice.json, sorted
    private static IReadOnlyList<string> MembershipConflictCodes()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "contracts", "openapi", "membershipservice.json")))
        {
            directory = directory.Parent;
        }

        if (directory is null)
        {
            throw new FileNotFoundException("Found no contracts/openapi/membershipservice.json above the test directory.");
        }

        using var contract = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory.FullName, "contracts", "openapi", "membershipservice.json")));
        var codes = new SortedSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty path in contract.RootElement.GetProperty("paths").EnumerateObject())
        {
            foreach (JsonProperty operation in path.Value.EnumerateObject())
            {
                if (operation.Value.ValueKind == JsonValueKind.Object && ConflictCodes(operation.Value) is { } values)
                {
                    codes.UnionWith(values);
                }
            }
        }

        return [.. codes];
    }

    // The codes of one operation's 409, or null when it has none
    private static List<string>? ConflictCodes(JsonElement operation)
    {
        if (!operation.TryGetProperty("responses", out JsonElement responses))
        {
            return null;
        }

        if (!responses.TryGetProperty("409", out JsonElement conflict))
        {
            return null;
        }

        if (!conflict.TryGetProperty("content", out JsonElement content))
        {
            return null;
        }

        if (!content.TryGetProperty("application/problem+json", out JsonElement problem))
        {
            return null;
        }

        if (!problem.TryGetProperty("schema", out JsonElement schema))
        {
            return null;
        }

        if (!schema.TryGetProperty("allOf", out JsonElement allOf))
        {
            return null;
        }

        var codes = new List<string>();
        foreach (JsonElement part in allOf.EnumerateArray())
        {
            if (part.TryGetProperty("properties", out JsonElement properties)
                && properties.TryGetProperty("code", out JsonElement code)
                && code.TryGetProperty("enum", out JsonElement values))
            {
                codes.AddRange(values.EnumerateArray().Select(value => value.GetString()).OfType<string>());
            }
        }

        return codes;
    }
}
