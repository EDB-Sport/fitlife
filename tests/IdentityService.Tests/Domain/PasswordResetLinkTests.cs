using IdentityService.Domain;

namespace IdentityService.Tests.Domain;

/// <summary>
/// Nulstillingslink (#1097): a link that sets a new password for one account, once, within an hour. Identity keeps only the hash
/// of its token.
/// </summary>
public sealed class PasswordResetLinkTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid AccountId = Guid.NewGuid();

    [Test]
    public void Create_ExpiresOneHourLater()
    {
        // Act
        var link = PasswordResetLink.Create(AccountId, "made-up-token", Now);

        // Assert
        Assert.That(link.ExpiresAt, Is.EqualTo(Now.AddHours(1)));
        Assert.That(link.AccountId, Is.EqualTo(AccountId));
        Assert.That(link.UsedAt, Is.Null);
    }

    [Test]
    public void Create_KeepsTheHashOfTheToken_NeverTheToken()
    {
        // Act
        var link = PasswordResetLink.Create(AccountId, "made-up-token", Now);

        // Assert
        Assert.That(link.TokenHash, Is.EqualTo(PasswordResetLink.HashToken("made-up-token")));
        Assert.That(link.TokenHash, Does.Not.Contain("made-up-token"));
    }

    [Test]
    public void HashToken_IsTheSameForTheSameToken_AndDiffersForAnother()
    {
        // Act
        string first = PasswordResetLink.HashToken("token-a");
        string again = PasswordResetLink.HashToken("token-a");
        string other = PasswordResetLink.HashToken("token-b");

        // Assert
        Assert.That(again, Is.EqualTo(first));
        Assert.That(other, Is.Not.EqualTo(first));
    }

    [TestCase("")]
    [TestCase(" ")]
    public void Create_WithoutAToken_Throws(string token)
    {
        // Act & Assert
        Assert.That(() => PasswordResetLink.Create(AccountId, token, Now), Throws.ArgumentException);
    }

    [Test]
    public void Use_WithinTheHour_IsUsedAndMarksTheTime()
    {
        // Arrange
        var link = PasswordResetLink.Create(AccountId, "made-up-token", Now);

        // Act
        PasswordResetLinkOutcome outcome = link.Use(Now.AddMinutes(59));

        // Assert
        Assert.That(outcome, Is.EqualTo(PasswordResetLinkOutcome.Used));
        Assert.That(link.UsedAt, Is.EqualTo(Now.AddMinutes(59)));
    }

    [Test]
    public void Use_ASecondTime_IsAlreadyUsed()
    {
        // Arrange
        var link = PasswordResetLink.Create(AccountId, "made-up-token", Now);
        link.Use(Now.AddMinutes(1));

        // Act
        PasswordResetLinkOutcome outcome = link.Use(Now.AddMinutes(2));

        // Assert
        Assert.That(outcome, Is.EqualTo(PasswordResetLinkOutcome.AlreadyUsed));
        Assert.That(link.UsedAt, Is.EqualTo(Now.AddMinutes(1)));
    }

    [TestCase(60)]
    [TestCase(61)]
    public void Use_AnHourOrMoreLater_IsExpiredAndStaysUnused(int minutes)
    {
        // Arrange
        var link = PasswordResetLink.Create(AccountId, "made-up-token", Now);

        // Act
        PasswordResetLinkOutcome outcome = link.Use(Now.AddMinutes(minutes));

        // Assert
        Assert.That(outcome, Is.EqualTo(PasswordResetLinkOutcome.Expired));
        Assert.That(link.UsedAt, Is.Null);
    }
}
