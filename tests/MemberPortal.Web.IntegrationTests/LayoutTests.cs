using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using NUnit.Framework;

namespace MemberPortal.Web.IntegrationTests;

/// <summary>The layout every page is rendered in: a skip link and a main landmark (#731).</summary>
[TestFixture]
public sealed class LayoutTests
{
    [Test]
    public async Task HomePage_HasTheSkipLinkAndTheMainLandmark()
    {
        // Arrange
        using var factory = new WebApplicationFactory<Program>();
        using HttpClient client = factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.GetAsync(new Uri("/", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        string content = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        Assert.That(content, Does.Contain("<main"));
        Assert.That(content, Does.Contain("id=\"main\""));
        Assert.That(content, Does.Contain("href=\"#main\""));
        Assert.That(content, Does.Contain("Spring til indhold"));
    }
}
