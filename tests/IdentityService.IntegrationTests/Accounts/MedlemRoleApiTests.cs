using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FitLife.Authentication;
using IdentityService.Application;
using IdentityService.Domain;
using Microsoft.IdentityModel.JsonWebTokens;

namespace IdentityService.IntegrationTests.Accounts;

/// <summary>
/// PUT /accounts/me/roles/medlem (#1101): an account that has joined Membership gives itself the role Medlem and gets a fresh
/// token with it, so an Admin or a Træner who joins becomes a member and keeps the staff role. Identity first asks Membership,
/// with the caller's own token, whether the account has a membership.
/// </summary>
public sealed class MedlemRoleApiTests
{
    private const string Hash = "AQAAAAIAAYagAAAAEhash";
    private static readonly Uri MyMedlemRole = new("/accounts/me/roles/medlem", UriKind.Relative);

    [TestCase(FitLifeRoles.Admin)]
    [TestCase(FitLifeRoles.Traener)]
    public async Task PutMyMedlemRole_AsStaffWithAMembership_GivesMedlemAndKeepsTheStaffRole(string staffRole)
    {
        // Arrange
        using var factory = new IdentityApiFactory();
        Account account = await StoredStaffAsync(factory, staffRole).ConfigureAwait(false);
        using HttpClient client = ClientFor(factory, account, staffRole, out _);

        // Act
        using HttpResponseMessage response = await client.PutAsync(MyMedlemRole, content: null).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(RolesOf(factory, account.Id).Select(role => role.Name), Is.EquivalentTo(new[] { staffRole, FitLifeRoles.Medlem }));
    }

    [TestCase(FitLifeRoles.Admin)]
    [TestCase(FitLifeRoles.Traener)]
    public async Task PutMyMedlemRole_AsStaffWithAMembership_AnswersAFreshTokenWithBothRoles(string staffRole)
    {
        // Arrange
        using var factory = new IdentityApiFactory();
        Account account = await StoredStaffAsync(factory, staffRole).ConfigureAwait(false);
        using HttpClient client = ClientFor(factory, account, staffRole, out _);

        // Act
        using HttpResponseMessage response = await client.PutAsync(MyMedlemRole, content: null).ConfigureAwait(false);

        // Assert: the portal signs in again with it, so the role shows at once, not from the next log-in
        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false);
        var token = new JsonWebToken(body.GetProperty("accessToken").GetString());
        Assert.That(token.Claims.Where(claim => string.Equals(claim.Type, FitLifeJwt.RoleClaim, StringComparison.Ordinal)).Select(claim => claim.Value), Is.EquivalentTo(new[] { staffRole, FitLifeRoles.Medlem }));
        Assert.That(token.GetClaim(FitLifeJwt.AccountIdClaim).Value, Is.EqualTo(account.Id.ToString()));
        Assert.That(body.GetProperty("expiresAt").GetDateTimeOffset(), Is.GreaterThan(factory.Time.GetUtcNow()));
    }

    [Test]
    public async Task PutMyMedlemRole_AsksMembershipWithTheCallersOwnToken()
    {
        // Arrange
        using var factory = new IdentityApiFactory();
        Account account = await StoredStaffAsync(factory, FitLifeRoles.Admin).ConfigureAwait(false);
        using HttpClient client = ClientFor(factory, account, FitLifeRoles.Admin, out string token);

        // Act
        using HttpResponseMessage response = await client.PutAsync(MyMedlemRole, content: null).ConfigureAwait(false);

        // Assert
        Assert.That(factory.Membership.BearerToken, Is.EqualTo(token));
    }

    [Test]
    public async Task PutMyMedlemRole_WithoutAMembership_Answers409AndGivesNoRole()
    {
        // Arrange
        using var factory = new IdentityApiFactory();
        factory.Membership.Answer = MembershipAnswer.NoMembership;
        Account account = await StoredStaffAsync(factory, FitLifeRoles.Traener).ConfigureAwait(false);
        using HttpClient client = ClientFor(factory, account, FitLifeRoles.Traener, out _);

        // Act
        using HttpResponseMessage response = await client.PutAsync(MyMedlemRole, content: null).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(await CodeOfAsync(response).ConfigureAwait(false), Is.EqualTo("NoMembership"));
        Assert.That(RolesOf(factory, account.Id), Is.EqualTo(new[] { Role.Traener }));
    }

    [Test]
    public async Task PutMyMedlemRole_WhenMembershipIsUnavailable_Answers503AndGivesNoRole()
    {
        // Arrange
        using var factory = new IdentityApiFactory();
        factory.Membership.Answer = MembershipAnswer.Unavailable;
        Account account = await StoredStaffAsync(factory, FitLifeRoles.Admin).ConfigureAwait(false);
        using HttpClient client = ClientFor(factory, account, FitLifeRoles.Admin, out _);

        // Act
        using HttpResponseMessage response = await client.PutAsync(MyMedlemRole, content: null).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
        Assert.That(await CodeOfAsync(response).ConfigureAwait(false), Is.EqualTo("MembershipUnavailable"));
        Assert.That(RolesOf(factory, account.Id), Is.EqualTo(new[] { Role.Admin }));
    }

    [Test]
    public async Task PutMyMedlemRole_WhenTheAccountIsAMedlemAlready_AnswersATokenAndChangesNothing()
    {
        // Arrange
        using var factory = new IdentityApiFactory();
        var account = Account.Create("mette@fitlife.example", Hash);
        await factory.Repository.AddAsync(account, CancellationToken.None).ConfigureAwait(false);
        using HttpClient client = ClientFor(factory, account, FitLifeRoles.Medlem, out _);

        // Act
        using HttpResponseMessage response = await client.PutAsync(MyMedlemRole, content: null).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(RolesOf(factory, account.Id), Is.EqualTo(new[] { Role.Medlem }));
    }

    [Test]
    public async Task PutMyMedlemRole_ForAnAccountThatIsGone_Answers404()
    {
        // Arrange: a valid token, but its account isn't stored
        using var factory = new IdentityApiFactory();
        using HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestTokens.For(Guid.NewGuid(), FitLifeRoles.Admin));

        // Act
        using HttpResponseMessage response = await client.PutAsync(MyMedlemRole, content: null).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task PutMyMedlemRole_WithoutAToken_Answers401()
    {
        // Arrange
        using var factory = new IdentityApiFactory();
        using HttpClient client = factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.PutAsync(MyMedlemRole, content: null).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    private static async Task<Account> StoredStaffAsync(IdentityApiFactory factory, string staffRole)
    {
        var account = Account.Create($"{Guid.NewGuid():N}@fitlife.example", Hash, Role.FromName(staffRole));
        await factory.Repository.AddAsync(account, CancellationToken.None).ConfigureAwait(false);
        return account;
    }

    private static HttpClient ClientFor(IdentityApiFactory factory, Account account, string role, out string token)
    {
        token = TestTokens.For(account.Id, role);
        HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static Role[] RolesOf(IdentityApiFactory factory, Guid id)
    {
        return [.. factory.Repository.Accounts.Single(account => account.Id == id).Roles];
    }

    private static async Task<string?> CodeOfAsync(HttpResponseMessage response)
    {
        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false);
        return body.GetProperty("code").GetString();
    }
}
