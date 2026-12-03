using System.Text.RegularExpressions;

namespace MemberPortal.Browser.Tests.Support;

/// <summary>
/// The URL check <see cref="BrowserLogIn.LogInAsync"/> waits for after a log-in (#1179): the page must be on the gateway's
/// scheme, host and port, so a redirect that drops <c>:8080</c> fails (#893). Runs in every test run, without a browser.
/// </summary>
public sealed class BrowserLogInTests
{
    private static readonly Uri Gateway = new("http://localhost:8080", UriKind.Absolute);

    [TestCase("http://localhost:8080/")]
    [TestCase("http://localhost:8080/overblik")]
    public void OnTheGateway_APageOnTheGatewaysPort_Matches(string address)
    {
        // Arrange
        Regex onTheGateway = BrowserLogIn.OnTheGateway(Gateway);

        // Act
        bool matches = onTheGateway.IsMatch(address);

        // Assert
        Assert.That(matches, Is.True);
    }

    [TestCase("http://localhost/")]
    [TestCase("http://localhost:5000/")]
    [TestCase("http://localhost:80800/")]
    [TestCase("https://localhost:8080/")]
    public void OnTheGateway_ARedirectThatDropsOrChangesThePort_DoesNotMatch(string address)
    {
        // Arrange
        Regex onTheGateway = BrowserLogIn.OnTheGateway(Gateway);

        // Act
        bool matches = onTheGateway.IsMatch(address);

        // Assert
        Assert.That(matches, Is.False);
    }
}
