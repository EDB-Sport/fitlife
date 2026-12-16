using IdentityService.Api;

namespace IdentityService.Tests.Api;

/// <summary>MVC logs an action's arguments with ToString() (at Debug), so the requests of Glemt adgangskode print neither the token, the password nor the address (#1097).</summary>
public sealed class ResetPasswordRequestTests
{
    [Test]
    public void ResetPasswordRequest_ToString_HasNeitherTokenNorPassword()
    {
        // Arrange
        var request = new ResetPasswordRequest("made-up-token", "made-up-password-2");

        // Act
        string text = request.ToString();

        // Assert
        Assert.That(text, Is.EqualTo("ResetPasswordRequest { }"));
    }

    [Test]
    public void CreatePasswordResetLinkRequest_ToString_HasNoAddress()
    {
        // Arrange
        var request = new CreatePasswordResetLinkRequest("anna@fitlife.example");

        // Act
        string text = request.ToString();

        // Assert
        Assert.That(text, Is.EqualTo("CreatePasswordResetLinkRequest { }"));
    }
}
