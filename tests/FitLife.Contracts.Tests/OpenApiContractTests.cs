using FitLife.Contracts.Testing;

namespace FitLife.Contracts.Tests;

/// <summary>
/// contracts/openapi/*.json in the working tree, as the service builds write them (#395).
/// A build on Windows must not turn a line break in a description into <c>\r\n</c>: CI writes <c>\n</c>, so the tree would be dirty after every local run.
/// An operation that <c>docs/domain/ACCESS.md</c> closes also lists its 401, and its 403 when a role is shut out (#784).
/// </summary>
public sealed class OpenApiContractTests
{
    private const string EscapedCarriageReturn = @"\r";

    [TestCase("bookingservice")]
    [TestCase("identityservice")]
    [TestCase("membershipservice")]
    public void Contract_AsTheBuildWroteIt_HasNoCarriageReturns(string service)
    {
        // Arrange
        string path = Path.Combine(RepoRoot(), "contracts", "openapi", service + ".json");

        // Act
        string contract = File.ReadAllText(path);

        // Assert
        Assert.That(contract, Does.Not.Contain('\r').And.Not.Contain(EscapedCarriageReturn), $"{path} has a carriage return; contracts use line feeds only.");
    }

    [TestCase("BookingService", "bookingservice")]
    [TestCase("IdentityService", "identityservice")]
    [TestCase("MembershipService", "membershipservice")]
    [TestCase("NotificationService", "notificationservice")]
    public void Contract_OfAnOperationThatNeedsAToken_ListsItsRefusals(string service, string contractName)
    {
        // Arrange
        string access = File.ReadAllText(Path.Combine(RepoRoot(), "docs", "domain", "ACCESS.md"));
        string contract = File.ReadAllText(Path.Combine(RepoRoot(), "contracts", "openapi", contractName + ".json"));

        // Act
        IReadOnlyList<string> missing = AccessTable.UndocumentedRefusals(service, access, contract);

        // Assert
        Assert.That(missing, Is.Empty, string.Join('\n', missing));
    }

    private static string RepoRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "FitLife.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("No FitLife.slnx above " + AppContext.BaseDirectory);
    }
}
