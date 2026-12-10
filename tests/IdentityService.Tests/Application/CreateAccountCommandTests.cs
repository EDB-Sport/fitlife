using IdentityService.Application;

namespace IdentityService.Tests.Application;

/// <summary>MVC logs an action's arguments with ToString() (at Debug), so the command prints neither the e-mail address nor the
/// password: both are personal data (#1283, before that #234).</summary>
public sealed class CreateAccountCommandTests
{
    [Test]
    public void ToString_HasNeitherTheEmailNorThePassword()
    {
        // Arrange
        var command = new CreateAccountCommand("anna@fitlife.example", "made-up-password-1");

        // Act
        string text = command.ToString();

        // Assert
        Assert.That(text, Is.EqualTo("CreateAccountCommand { }"));
    }
}
