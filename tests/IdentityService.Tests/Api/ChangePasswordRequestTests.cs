using IdentityService.Api;

namespace IdentityService.Tests.Api;

/// <summary>MVC logs an action's arguments with ToString() (at Debug), so the request prints neither password (#1195).</summary>
public sealed class ChangePasswordRequestTests
{
    [Test]
    public void ToString_HasNeitherPassword()
    {
        // Arrange
        var request = new ChangePasswordRequest("made-up-password-1", "made-up-password-2");

        // Act
        string text = request.ToString();

        // Assert
        Assert.That(text, Is.EqualTo("ChangePasswordRequest { }"));
    }
}
