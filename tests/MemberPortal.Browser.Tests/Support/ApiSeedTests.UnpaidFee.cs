using System.Net;
using Microsoft.Extensions.Time.Testing;

namespace MemberPortal.Browser.Tests.Support;

// The member with an unpaid fee (#966): the other half of the class, apart for the file-size limit
public sealed partial class ApiSeedTests
{
    /// <summary>
    /// A member with an unpaid fee (#966): the account and log-in of <see cref="ApiSeed.RegisterMemberAsync"/>, and the join
    /// carries the payment mock's declined example, so the membership starts in Betaling mangler and "Betal nu" has a
    /// fee to pay. The join's answer is checked, so a flow never runs against a member who owes nothing.
    /// </summary>
    /// <returns>A task that completes when the requests are proven.</returns>
    [Test]
    public async Task RegisterMemberWithUnpaidFee_OneRun_JoinsWithTheDeclinedExampleAndIsPaymentMissing()
    {
        using var handler = new RecordingHandler((request, body) => (request.Method, PathOf(request)) switch
        {
            (var method, "/api/identity/accounts") when method == HttpMethod.Post =>
                Json(HttpStatusCode.Created, new { id = Guid.NewGuid(), email = EmailIn(body), roles = MedlemRoles }),
            (var method, "/api/identity/tokens") when method == HttpMethod.Post =>
                Json(HttpStatusCode.OK, new { accessToken = $"token-{EmailIn(body)}" }),
            (var method, "/api/membership/members") when method == HttpMethod.Post =>
                Json(HttpStatusCode.Created, new { memberId = Guid.NewGuid(), membershipStatus = "PaymentMissing", isActive = false }),
            (var method, var path) => throw new InvalidOperationException($"Unexpected request: {method} {path}"),
        });
        using var seed = new ApiSeed(BaseAddress, handler, new FakeTimeProvider(Now), TrainerPassword);

        SeededMember member = await seed.RegisterMemberWithUnpaidFeeAsync().ConfigureAwait(false);

        Assert.That(handler.Requests, Has.Count.EqualTo(3), "the account, the log-in and the join");
        RecordedRequest join = handler.Requests[2];
        Assert.Multiple(() =>
        {
            Assert.That(join.Method, Is.EqualTo(HttpMethod.Post));
            Assert.That(join.Path, Is.EqualTo("/api/membership/members"));
            Assert.That(join.Authorization, Is.EqualTo($"Bearer token-{member.Email}"), "the new account joins with its own token");
            Assert.That(join.MockResponseName, Is.EqualTo("charge-declined"), "the payment mock's declined example");
        });
    }

    /// <summary>
    /// A join that didn't end in Betaling mangler is an error: the flow would otherwise click a "Betal nu" that the
    /// page never shows, and the message would not say why (#966).
    /// </summary>
    /// <returns>A task that completes when the error is proven.</returns>
    [Test]
    public async Task RegisterMemberWithUnpaidFee_WhenTheMockApproves_Throws()
    {
        using var handler = new RecordingHandler((request, body) => (request.Method, PathOf(request)) switch
        {
            (var method, "/api/identity/accounts") when method == HttpMethod.Post =>
                Json(HttpStatusCode.Created, new { id = Guid.NewGuid(), email = EmailIn(body), roles = MedlemRoles }),
            (var method, "/api/identity/tokens") when method == HttpMethod.Post =>
                Json(HttpStatusCode.OK, new { accessToken = $"token-{EmailIn(body)}" }),
            (var method, "/api/membership/members") when method == HttpMethod.Post =>
                Json(HttpStatusCode.Created, new { memberId = Guid.NewGuid(), membershipStatus = "Active", isActive = true }),
            (var method, var path) => throw new InvalidOperationException($"Unexpected request: {method} {path}"),
        });
        using var seed = new ApiSeed(BaseAddress, handler, new FakeTimeProvider(Now), TrainerPassword);

        await Assert.ThatAsync(async () => await seed.RegisterMemberWithUnpaidFeeAsync().ConfigureAwait(false),
            Throws.InvalidOperationException.With.Message.Contains("PaymentMissing")).ConfigureAwait(false);
    }
}
