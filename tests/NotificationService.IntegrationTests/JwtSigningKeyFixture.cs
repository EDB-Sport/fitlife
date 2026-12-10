namespace NotificationService.IntegrationTests;

/// <summary>
/// Runs the shared <see cref="JwtSigningKeySetUp"/> for every host this test assembly starts: NUnit finds a
/// <c>[SetUpFixture]</c> only in the assembly it runs, not in a referenced project, so each integration-test project
/// anchors the shared fixture here (#1069).
/// </summary>
[SetUpFixture]
public sealed class JwtSigningKeyFixture : JwtSigningKeySetUp
{
}
