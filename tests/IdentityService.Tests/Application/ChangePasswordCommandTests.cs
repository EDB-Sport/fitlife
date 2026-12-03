using IdentityService.Application;

namespace IdentityService.Tests.Application;

/// <summary>Neither password is ever logged (TEAM003), also not through the command's ToString() (#1195).</summary>
public sealed class ChangePasswordCommandTests
{
    [Test]
    public void ToString_HasTheAccountIdButNeitherPassword()
    {
        // Arrange
        var accountId = new Guid("00000000-0000-0000-0000-000000000001");
        var command = new ChangePasswordCommand(accountId, "made-up-password-1", "made-up-password-2");

        // Act
        string text = command.ToString();

        // Assert
        Assert.That(text, Is.EqualTo("ChangePasswordCommand { AccountId = 00000000-0000-0000-0000-000000000001 }"));
    }
}
