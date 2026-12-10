using NUnit.Framework;

namespace FitLife.Contracts.Testing;

/// <summary>
/// Gives every service the tests start the test signing key, in one place (#260, #169, #894, #1069): <c>AddFitLifeJwtAuthentication()</c>
/// checks <c>Jwt:SigningKey</c> at start-up, so no host starts without it. Compose gets the key from Vault.
/// </summary>
/// <remarks>
/// NUnit finds a <c>[SetUpFixture]</c> only in the assembly it runs, not in a referenced project, so each integration-test
/// project declares a small <c>[SetUpFixture]</c> subclass of this class.
/// </remarks>
public class JwtSigningKeySetUp
{
    private const string Variable = "Jwt__SigningKey";

    /// <summary>Sets the key for every host started in this test run.</summary>
    [OneTimeSetUp]
    public void SetTheTestKey()
    {
        Environment.SetEnvironmentVariable(Variable, TestTokens.SigningKey);
    }

    /// <summary>Removes it again.</summary>
    [OneTimeTearDown]
    public void RemoveTheTestKey()
    {
        Environment.SetEnvironmentVariable(Variable, null);
    }
}
