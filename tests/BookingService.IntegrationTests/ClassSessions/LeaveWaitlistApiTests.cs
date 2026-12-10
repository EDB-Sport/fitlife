using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using BookingService.Application;
using BookingService.Domain;
using FitLife.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace BookingService.IntegrationTests.ClassSessions;

/// <summary>A member leaves the waitlist with their token; the route has no member id (#264).</summary>
public sealed class LeaveWaitlistApiTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task DeleteMyWaitlistEntry_WithoutAToken_ReturnsUnauthorized()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        ClassSession classSession = await StoredAsync(factory, Guid.NewGuid()).ConfigureAwait(false);
        using HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = null;

        // Act
        using HttpResponseMessage response = await client.DeleteAsync(MyWaitlistEntryOn(classSession)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task DeleteMyWaitlistEntry_WithoutTheRoleMedlem_Returns403()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        var memberId = Guid.NewGuid();
        factory.Membership.Answer = MemberLookup.Found(memberId, isActive: true);
        ClassSession classSession = await StoredAsync(factory, memberId).ConfigureAwait(false);
        using HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestTokens.For(Guid.NewGuid(), FitLifeRoles.Traener));

        // Act
        using HttpResponseMessage response = await client.DeleteAsync(MyWaitlistEntryOn(classSession)).ConfigureAwait(false);

        // Assert: the token's account is a member with a waitlist entry here, so only the role stops the leave
        ClassSession? stored = await LoadAsync(factory, classSession.Id).ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That(stored?.Waitlist.Select(entry => entry.MemberId), Is.EqualTo(new[] { memberId }), "the waitlist entry is kept");
        });
    }

    [Test]
    public async Task DeleteMyWaitlistEntry_WhenIAmFirst_ReturnsNoContentAndTheNextMemberIsFirst()
    {
        // Arrange: capacity 1, two members wait, and the first one's token is used
        using BookingApiFactory factory = Factory();
        var firstMemberId = Guid.NewGuid();
        var nextMemberId = Guid.NewGuid();
        var firstAccountId = Guid.NewGuid();
        factory.Membership.AnswerByAccount[firstAccountId] = MemberLookup.Found(firstMemberId, isActive: true);
        ClassSession classSession = await StoredAsync(factory, firstMemberId, nextMemberId).ConfigureAwait(false);
        using HttpClient firstClient = ClientFor(factory, firstAccountId);

        // Act
        using HttpResponseMessage response = await firstClient.DeleteAsync(MyWaitlistEntryOn(classSession)).ConfigureAwait(false);

        // Assert
        ClassSession? stored = await LoadAsync(factory, classSession.Id).ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
            Assert.That(stored?.Waitlist.Select(entry => entry.MemberId), Is.EqualTo(new[] { nextMemberId }), "the next member is first");
        });
    }

    [Test]
    public async Task DeleteMyWaitlistEntry_WhenIHaveNone_ReturnsNotFound()
    {
        // Arrange: the token's member is not on the waitlist, where another member waits
        using BookingApiFactory factory = Factory();
        var waitingMemberId = Guid.NewGuid();
        ClassSession classSession = await StoredAsync(factory, waitingMemberId).ConfigureAwait(false);
        using HttpClient client = factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.DeleteAsync(MyWaitlistEntryOn(classSession)).ConfigureAwait(false);

        // Assert
        (HttpStatusCode Status, string? Code) problem = await StatusAndCodeAsync(response).ConfigureAwait(false);
        ClassSession? stored = await LoadAsync(factory, classSession.Id).ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(problem, Is.EqualTo((HttpStatusCode.NotFound, "NoWaitlistEntry")));
            Assert.That(stored?.Waitlist.Select(entry => entry.MemberId), Is.EqualTo(new[] { waitingMemberId }), "the other member keeps their entry");
        });
    }

    [Test]
    public async Task DeleteMyWaitlistEntry_WhenTheAccountIsNotAMember_ReturnsNotFound()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        factory.Membership.Answer = MemberLookup.NotAMember;
        var waitingMemberId = Guid.NewGuid();
        ClassSession classSession = await StoredAsync(factory, waitingMemberId).ConfigureAwait(false);
        using HttpClient client = factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.DeleteAsync(MyWaitlistEntryOn(classSession)).ConfigureAwait(false);

        // Assert
        Assert.That(await StatusAndCodeAsync(response).ConfigureAwait(false), Is.EqualTo((HttpStatusCode.NotFound, "NoWaitlistEntry")));
    }

    [Test]
    public async Task DeleteMyWaitlistEntry_OnAnUnknownClassSession_ReturnsNotFound()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        using HttpClient client = factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.DeleteAsync(new Uri($"/class-sessions/{Guid.NewGuid()}/waitlist/mine", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(await StatusAndCodeAsync(response).ConfigureAwait(false), Is.EqualTo((HttpStatusCode.NotFound, "ClassSessionNotFound")));
    }

    [Test]
    public async Task DeleteMyWaitlistEntry_WhenMembershipIsUnavailable_Returns503WithCode()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        factory.Membership.Answer = MemberLookup.Unavailable;
        ClassSession classSession = await StoredAsync(factory, Guid.NewGuid()).ConfigureAwait(false);
        using HttpClient client = factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.DeleteAsync(MyWaitlistEntryOn(classSession)).ConfigureAwait(false);

        // Assert
        Assert.That(await StatusAndCodeAsync(response).ConfigureAwait(false), Is.EqualTo((HttpStatusCode.ServiceUnavailable, "MembershipUnavailable")));
    }

    [Test]
    public async Task DeleteMyWaitlistEntry_AsksMembershipWithTheTokensAccountIdAndTheTokenUnchanged()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        ClassSession classSession = await StoredAsync(factory, Guid.NewGuid()).ConfigureAwait(false);
        var accountId = Guid.NewGuid();
        string token = TestTokens.For(accountId);
        using HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Act
        using HttpResponseMessage response = await client.DeleteAsync(MyWaitlistEntryOn(classSession)).ConfigureAwait(false);

        // Assert: the account id is the token's sub claim, and the token goes on without its "Bearer " prefix
        Assert.That((factory.Membership.AskedAccountId, factory.Membership.AskedBearerToken), Is.EqualTo(((Guid?)accountId, token)));
    }

    private static async Task<ClassSession> StoredAsync(BookingApiFactory factory, params Guid[] waitingMemberIds)
    {
        var classSession = new ClassSession(Guid.NewGuid(), new Capacity(1), Now.AddDays(1), new ClassSessionDetails(Guid.NewGuid(), Guid.NewGuid(), new Instructor("Mette"), TimeSpan.FromMinutes(60)));
        classSession.Reserve(Guid.NewGuid(), factory.Clock);
        foreach (Guid waitingMemberId in waitingMemberIds)
        {
            classSession.JoinWaitlist(waitingMemberId, factory.Clock);
        }

        await factory.AddAsync(classSession).ConfigureAwait(false);
        return classSession;
    }

    private static async Task<ClassSession?> LoadAsync(BookingApiFactory factory, Guid classSessionId)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        IClassSessionRepository repository = scope.ServiceProvider.GetRequiredService<IClassSessionRepository>();
        return await repository.GetByIdAsync(classSessionId, CancellationToken.None).ConfigureAwait(false);
    }

    private static HttpClient ClientFor(BookingApiFactory factory, Guid accountId)
    {
        HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestTokens.For(accountId));
        return client;
    }

    private static Uri MyWaitlistEntryOn(ClassSession classSession)
    {
        return new Uri($"/class-sessions/{classSession.Id}/waitlist/mine", UriKind.Relative);
    }

    private static async Task<(HttpStatusCode Status, string? Code)> StatusAndCodeAsync(HttpResponseMessage response)
    {
        ProblemDetails? problem = await response.Content.ReadFromJsonAsync<ProblemDetails>().ConfigureAwait(false);
        object? code = null;
        problem?.Extensions.TryGetValue("code", out code);
        return (response.StatusCode, code?.ToString());
    }

    private static BookingApiFactory Factory()
    {
        return new BookingApiFactory(MongoDbContainerSetUp.ConnectionString, $"booking-{Guid.NewGuid():N}", new FakeTimeProvider(Now));
    }
}
