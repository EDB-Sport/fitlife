using IdentityService.Api;

namespace IdentityService.Tests.Api;

/// <summary>MVC logs an action's arguments with ToString() (at Debug), so the request prints neither the e-mail address nor the
/// password: both are personal data (#1283, before that #234).</summary>
public sealed class CreateAccountRequestTests
{
    [Test]
    public void ToString_HasNeitherTheEmailNorThePassword()
    {
        // Arrange
        var request = new CreateAccountRequest("anna@fitlife.example", "made-up-password-1");

        // Act
        string text = request.ToString();

        // Assert
        Assert.That(text, Is.EqualTo("CreateAccountRequest { }"));
    }
}
