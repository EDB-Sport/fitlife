using IdentityService.Domain;

namespace IdentityService.Tests.Domain;

/// <summary>A person changes their own password (#1195): the account takes the new hash, never the password.</summary>
public sealed class AccountPasswordTests
{
    private const string OldHash = "AQAAAAIAAYagAAAAEold";
    private const string NewHash = "AQAAAAIAAYagAAAAEnew";

    [Test]
    public void SetPasswordHash_KeepsTheNewHash()
    {
        // Arrange
        var account = Account.Create("anna@fitlife.example", OldHash);

        // Act
        account.SetPasswordHash(NewHash);

        // Assert
        Assert.That(account.PasswordHash, Is.EqualTo(NewHash));
    }

    [TestCase("")]
    [TestCase(" ")]
    public void SetPasswordHash_WithoutAHash_ThrowsAndKeepsTheOldOne(string hash)
    {
        // Arrange
        var account = Account.Create("anna@fitlife.example", OldHash);

        // Act & Assert
        Assert.That(() => account.SetPasswordHash(hash), Throws.ArgumentException);
        Assert.That(account.PasswordHash, Is.EqualTo(OldHash));
    }
}
