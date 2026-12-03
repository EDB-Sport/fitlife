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
    [TestCase("TooFarAhead", "Du kan tidligst tilmelde dig 4 uger før holdet starter.")]
    [TestCase("ClassSessionCancelled", "Holdet er aflyst.")]
    [TestCase("WaitlistClosed", "Ventelisten lukker 2 timer før start.")]
    [TestCase("ClassSessionNotFull", "Der er en ledig plads. Tilmeld dig den i stedet.")]
    [TestCase("MemberAlreadyOnWaitlist", "Du står allerede på ventelisten.")]
    [TestCase("ConcurrentChange", "Holdet blev ændret imens. Prøv igen.")]
    [TestCase("NoWaitlist", "Personlig træning har ingen venteliste.")]
    [TestCase("CapacityOverLimit", "Der kan højst være 200 pladser på et hold.")]
    [TestCase("DurationOverLimit", "Et hold kan højst vare 240 minutter.")]
    [TestCase("StartTooFarAhead", "Starttiden kan højst være et år frem.")]
    [TestCase("InstructorNameTooLong", "Instruktørens navn kan højst være 100 tegn.")]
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
    public void ErrorSentences_ForMembershipsConcurrentChange_IsAboutTheMembershipNotTheClassSession()
    {
        // Act: Membership's 409 when a save loses to another request on the same membership (#945, #1095)
        string shown = ErrorSentences.ForMembershipCode("ConcurrentChange");

        // Assert: Booking's answer with the same code keeps its sentence about the class session
        Assert.That(shown, Is.EqualTo("Dit medlemskab blev ændret imens. Prøv igen."));
        Assert.That(ErrorSentences.ForCode("ConcurrentChange"), Is.EqualTo("Holdet blev ændret imens. Prøv igen."));
    }

    [TestCase("NoSuchCode")]
    [TestCase("")]
    [TestCase(null)]
    public void ErrorSentences_ForAnUnknownMembershipCode_GivesTheGenericSentence(string? code)
    {
        // Act
        string shown = ErrorSentences.ForMembershipCode(code);

        // Assert
        Assert.That(shown, Is.EqualTo(ErrorSentences.Generic));
    }

    [Test]
    public void ErrorSentences_ForEveryConflictCodeMembershipAnswers_GivesItsOwnSentence()
    {
        // Arrange: the codes in Membership's committed contract, which the service's ProblemCodesAttribute fills
        IReadOnlyList<string> codes = ProblemCodes("membershipservice.json", status: "409");
        Assert.That(codes, Does.Contain("PaymentInProgress"), "Membership's contract lists no 409 codes.");

        // Act
        string[] generic = [.. codes.Where(code => string.Equals(ErrorSentences.ForMembershipCode(code), ErrorSentences.Generic, StringComparison.Ordinal))];

        // Assert: a new code fails here until ErrorSentences has its sentence
        Assert.That(generic, Is.Empty, "A 409 code Membership answers has no sentence in ErrorSentences.");
    }

    [Test]
    public void ErrorSentences_ForEveryConflictCodeMembershipAnswers_IsNoSentenceOfBooking()
    {
        // Arrange: every sentence Booking's codes give. MembershipNotActive is the one sentence both services share: it names the membership (#207, #211)
        IReadOnlyList<string> membershipCodes = ProblemCodes("membershipservice.json", status: "409");
        Assert.That(membershipCodes, Does.Contain("ConcurrentChange"), "Membership's contract lists no 409 codes.");
        HashSet<string> bookingSentences = [.. ProblemCodes("bookingservice.json", status: null).Select(ErrorSentences.ForCode)];
        bookingSentences.Remove(ErrorSentences.Generic);

        // Act
        string[] fromBooking =
        [
            .. membershipCodes
                .Where(code => !string.Equals(code, "MembershipNotActive", StringComparison.Ordinal))
                .Where(code => bookingSentences.Contains(ErrorSentences.ForMembershipCode(code))),
        ];

        // Assert: a code both services answer, such as ConcurrentChange, needs its own sentence here
        Assert.That(fromBooking, Is.Empty, "A 409 code Membership answers shows a sentence about Booking's class sessions.");
    }

    // The problem-details codes in one committed contracts/openapi file, sorted: those of one response status, or of every status when it is null
    private static IReadOnlyList<string> ProblemCodes(string contractFile, string? status)
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "contracts", "openapi", contractFile)))
        {
            directory = directory.Parent;
        }

        if (directory is null)
        {
            throw new FileNotFoundException($"Found no contracts/openapi/{contractFile} above the test directory.");
        }

        using var contract = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory.FullName, "contracts", "openapi", contractFile)));
        var codes = new SortedSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty path in contract.RootElement.GetProperty("paths").EnumerateObject())
        {
            foreach (JsonProperty operation in path.Value.EnumerateObject())
            {
                if (operation.Value.ValueKind == JsonValueKind.Object && ProblemCodesOf(operation.Value, status) is { } values)
                {
                    codes.UnionWith(values);
                }
            }
        }

        return [.. codes];
    }

    // The codes of one operation's problem+json responses (those of one status, or every status when it is null), or null when it has none
    private static List<string>? ProblemCodesOf(JsonElement operation, string? status)
    {
        if (!operation.TryGetProperty("responses", out JsonElement responses))
        {
            return null;
        }

        var codes = new List<string>();
        foreach (JsonProperty response in responses.EnumerateObject())
        {
            if (status is null || string.Equals(response.Name, status, StringComparison.Ordinal))
            {
                codes.AddRange(CodesOfResponse(response.Value));
            }
        }

        return codes;
    }

    // The codes in a response's problem+json schema, none when it has no such body
    private static IEnumerable<string> CodesOfResponse(JsonElement response)
    {
        if (response.TryGetProperty("content", out JsonElement content)
            && content.TryGetProperty("application/problem+json", out JsonElement problem)
            && problem.TryGetProperty("schema", out JsonElement schema)
            && schema.TryGetProperty("allOf", out JsonElement allOf))
        {
            return allOf.EnumerateArray().SelectMany(CodesOfPart);
        }

        return [];
    }

    private static IEnumerable<string> CodesOfPart(JsonElement part)
    {
        if (part.TryGetProperty("properties", out JsonElement properties)
            && properties.TryGetProperty("code", out JsonElement code)
            && code.TryGetProperty("enum", out JsonElement values))
        {
            return values.EnumerateArray().Select(value => value.GetString()).OfType<string>();
        }

        return [];
    }
}
