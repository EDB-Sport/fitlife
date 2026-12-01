using System.Net;
using System.Text;
using MemberPortal.Web.Clients;

namespace MemberPortal.Web.Tests;

/// <summary>
/// <see cref="ClientResult{T}"/> (made by <see cref="ClientResult"/>) and <see cref="ProblemDetailsReader"/> (#730): every portal client returns ok with the value or a
/// problem with its status and <c>code</c>, and the reader is the one place that parses a service's problem details.
/// </summary>
public sealed class ClientResultTests
{
    [Test]
    public async Task ProblemDetailsReader_WithACode_ReturnsTheCode()
    {
        // Arrange
        using var response = new HttpResponseMessage(HttpStatusCode.Conflict)
        {
            Content = new StringContent("""{"title":"The class session is full.","status":409,"code":"ClassSessionFull"}""", Encoding.UTF8, "application/problem+json"),
        };

        // Act
        string code = await ProblemDetailsReader.ReadCodeAsync(response, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(code, Is.EqualTo("ClassSessionFull"));
    }

    [Test]
    public async Task ProblemDetailsReader_WithNoBody_ReturnsAnEmptyCode()
    {
        // Arrange
        using var response = new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent(string.Empty) };

        // Act
        string code = await ProblemDetailsReader.ReadCodeAsync(response, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(code, Is.Empty);
    }

    [TestCase("""{"title":"Conflict","status":409}""")]
    [TestCase("""{"code":42}""")]
    [TestCase("""["ClassSessionFull"]""")]
    [TestCase("<html>Bad gateway</html>")]
    public async Task ProblemDetailsReader_WithNoStringCode_ReturnsAnEmptyCode(string body)
    {
        // Arrange
        using var response = new HttpResponseMessage(HttpStatusCode.Conflict) { Content = new StringContent(body) };

        // Act
        string code = await ProblemDetailsReader.ReadCodeAsync(response, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(code, Is.Empty);
    }

    [Test]
    public void ClientResult_Ok_HasTheValue()
    {
        // Act
        var result = ClientResult.Ok("the value");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsOk, Is.True);
            Assert.That(result.Value, Is.EqualTo("the value"));
            Assert.That(result.Code, Is.Empty);
        });
    }

    [Test]
    public void ClientResult_Problem_HasTheCodeAndTheStatus()
    {
        // Act
        var result = ClientResult.Problem<string>(HttpStatusCode.Conflict, "ClassSessionFull");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsOk, Is.False);
            Assert.That(result.Status, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(result.Code, Is.EqualTo("ClassSessionFull"));
            Assert.That(result.Value, Is.Null);
        });
    }
}
