namespace MemberPortal.Web.Tests;

/// <summary>A rejection's <c>code</c> becomes one plain Danish sentence; anything else the generic one (#207).</summary>
public sealed class ErrorSentencesTests
{
    [TestCase("ClassSessionFull", "Holdet er fuldt. Du kan skrive dig på ventelisten.")]
    [TestCase("MemberAlreadyHasReservation", "Du har allerede en plads på holdet.")]
    [TestCase("MembershipNotActive", "Dit medlemskab er ikke aktivt.")]
    [TestCase("MembershipUnavailable", "Vi kan ikke tjekke dit medlemskab lige nu. Prøv igen om lidt.")]
    [TestCase("ClassSessionNotFound", "Holdet findes ikke længere.")]
    public void ErrorSentences_ForBookingsCode_GivesItsSentence(string code, string sentence)
    {
        // Act
        string shown = ErrorSentences.ForCode(code);

        // Assert
        Assert.That(shown, Is.EqualTo(sentence));
    }

    [TestCase("TooFarAhead")]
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
}
