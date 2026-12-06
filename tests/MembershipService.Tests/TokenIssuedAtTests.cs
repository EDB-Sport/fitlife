using System.Security.Claims;
using MembershipService.Api;

namespace MembershipService.Tests;

/// <summary>
/// When the token was written, read from its <c>iat</c> claim, which Identity writes in whole seconds since 1970 (#1335). A
/// token without a readable one gives null, and then a token without a staff role ends the Personalemedlemskab as before (#1162).
/// </summary>
public sealed class TokenIssuedAtTests
{
    [Test]
    public void Read_WithIat_IsThatSecond()
    {
        // Arrange: 2026-12-02 09:00:00 UTC
        ClaimsPrincipal user = UserWith(new Claim("iat", "1796202000"));

        // Act
        DateTimeOffset? issuedAt = TokenIssuedAt.Read(user);

        // Assert
        Assert.That(issuedAt, Is.EqualTo(new DateTimeOffset(2026, 12, 2, 9, 0, 0, TimeSpan.Zero)));
    }

    [Test]
    public void Read_WithoutIat_IsNull()
    {
        // Arrange
        ClaimsPrincipal user = UserWith(new Claim("sub", "account-1"));

        // Act
        DateTimeOffset? issuedAt = TokenIssuedAt.Read(user);

        // Assert
        Assert.That(issuedAt, Is.Null);
    }

    [TestCase("not-a-number")]
    [TestCase("-1")]
    [TestCase("99999999999999")]
    public void Read_WithAnIatThatIsNotASecondSince1970_IsNull(string iat)
    {
        // Arrange
        ClaimsPrincipal user = UserWith(new Claim("iat", iat));

        // Act
        DateTimeOffset? issuedAt = TokenIssuedAt.Read(user);

        // Assert
        Assert.That(issuedAt, Is.Null);
    }

    private static ClaimsPrincipal UserWith(Claim claim)
    {
        return new ClaimsPrincipal(new ClaimsIdentity([claim], authenticationType: "Bearer"));
    }
}
