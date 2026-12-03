using MembershipService.Domain;

namespace MembershipService.Tests;

/// <summary>A member keeps the id of the account that joined (CONTEXT-MAP section 3, "Sign-up takes two steps").</summary>
public sealed class MemberTests
{
    [Test]
    public void Join_WithAnAccountId_KeepsTheAccountId()
    {
        // Arrange
        const string accountId = "account-1";

        // Act
        var member = Member.Join(accountId);

        // Assert
        Assert.That(member.AccountId, Is.EqualTo(accountId));
        Assert.That(member.Id, Is.Not.EqualTo(Guid.Empty));
    }

    [TestCase("")]
    [TestCase("   ")]
    public void Join_WithoutAnAccountId_IsRejected(string accountId)
    {
        // Arrange
        Action act = () => Member.Join(accountId);

        // Act & Assert
        Assert.That(act, Throws.ArgumentException);
    }

    [TestCase("Anna Holm", "Anna Holm")]
    [TestCase("  Anna Holm ", "Anna Holm")]
    [TestCase("   ", null)]
    [TestCase(null, null)]
    public void Join_WithAName_KeepsItTrimmed_AndABlankOneAsNone(string? given, string? expected)
    {
        // Act
        var member = Member.Join("account-1", given);

        // Assert
        Assert.That(member.Name, Is.EqualTo(expected));
    }

    [Test]
    public void Join_HidesTheFirstName()
    {
        // Act
        var member = Member.Join("account-1", "Anna Holm");

        // Assert
        Assert.That(member.ShowsFirstName, Is.False);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void ChooseNameVisibility_KeepsTheLatestChoice(bool visible)
    {
        // Arrange
        var member = Member.Join("account-1", "Anna Holm");
        member.ChooseNameVisibility(!visible);

        // Act
        member.ChooseNameVisibility(visible);

        // Assert
        Assert.That(member.ShowsFirstName, Is.EqualTo(visible));
    }

    [TestCase("Anna Holm", "Anna")]
    [TestCase("Anna", "Anna")]
    [TestCase("Anna-Marie Holm Lund", "Anna-Marie")]
    [TestCase(null, null)]
    public void FirstName_IsTheFirstWordOfTheName(string? name, string? expected)
    {
        // Act
        var member = Member.Join("account-1", name);

        // Assert
        Assert.That(member.FirstName, Is.EqualTo(expected));
    }
}
