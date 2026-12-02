using System.Net;
using IdentityService.Application;
using IdentityService.Clients;

namespace IdentityService.Tests.Clients;

/// <summary>Membership's GET members/me with the caller's token (#1101): the status code is the answer, never an exception.</summary>
public sealed class MembershipClientTests
{
    private static readonly Uri MembershipAddress = new("http://membership.test/", UriKind.Absolute);

    [TestCase(HttpStatusCode.OK, MembershipAnswer.HasMembership)]
    [TestCase(HttpStatusCode.NotFound, MembershipAnswer.NoMembership)]
    [TestCase(HttpStatusCode.Unauthorized, MembershipAnswer.Unavailable)]
    [TestCase(HttpStatusCode.InternalServerError, MembershipAnswer.Unavailable)]
    public async Task FindMembershipAsync_ReadsTheStatusCode(HttpStatusCode status, MembershipAnswer expected)
    {
        // Arrange
        using var handler = new StubHandler(_ => new HttpResponseMessage(status));
        using var http = new HttpClient(handler) { BaseAddress = MembershipAddress };

        // Act
        MembershipAnswer answer = await new MembershipClient(http).FindMembershipAsync("the-token", CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(answer, Is.EqualTo(expected));
    }

    [Test]
    public async Task FindMembershipAsync_AsksMembersMeWithTheCallersToken()
    {
        // Arrange
        HttpRequestMessage? asked = null;
        using var handler = new StubHandler(request =>
        {
            asked = request;
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        using var http = new HttpClient(handler) { BaseAddress = MembershipAddress };

        // Act
        await new MembershipClient(http).FindMembershipAsync("the-token", CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(asked?.RequestUri, Is.EqualTo(new Uri(MembershipAddress, "members/me")));
        Assert.That(asked?.Headers.Authorization?.ToString(), Is.EqualTo("Bearer the-token"));
    }

    [Test]
    public async Task FindMembershipAsync_WithoutAConnection_IsUnavailable()
    {
        // Arrange
        using var handler = new StubHandler(_ => throw new HttpRequestException("No connection."));
        using var http = new HttpClient(handler) { BaseAddress = MembershipAddress };

        // Act
        MembershipAnswer answer = await new MembershipClient(http).FindMembershipAsync("the-token", CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(answer, Is.EqualTo(MembershipAnswer.Unavailable));
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(answer(request));
        }
    }
}
