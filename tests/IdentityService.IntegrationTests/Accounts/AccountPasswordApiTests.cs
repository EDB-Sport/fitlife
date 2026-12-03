using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FitLife.Authentication;
using IdentityService.Domain;

namespace IdentityService.IntegrationTests.Accounts;

/// <summary>
/// PUT /accounts/me/password (#1195): a logged-in person changes their own password with the current one. The account is the
/// token's <c>sub</c>, never the body or the path; any role may.
/// </summary>
public sealed class AccountPasswordApiTests
{
    private const string Email = "anna@fitlife.example";
    private const string Password = "made-up-password-1";
    private const string NewPassword = "made-up-password-2";

    private static readonly Uri Accounts = new("/accounts", UriKind.Relative);
    private static readonly Uri Tokens = new("/tokens", UriKind.Relative);
    private static readonly Uri MyPassword = new("/accounts/me/password", UriKind.Relative);

    [Test]
    public async Task PutPassword_WithTheRightCurrentPassword_Returns204AndTheNewOneLogsIn()
    {
        // Arrange
        using var factory = new IdentityApiFactory();
        using HttpClient client = await LoggedInClientAsync(factory, Email).ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await client.PutAsJsonAsync(MyPassword, new { currentPassword = Password, newPassword = NewPassword }).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(await LogInStatusAsync(client, Email, NewPassword).ConfigureAwait(false), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await LogInStatusAsync(client, Email, Password).ConfigureAwait(false), Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task PutPassword_WithAWrongCurrentPassword_Returns409WrongPasswordAndChangesNothing()
    {
        // Arrange
        using var factory = new IdentityApiFactory();
        using HttpClient client = await LoggedInClientAsync(factory, Email).ConfigureAwait(false);
        string hashBefore = HashOf(factory, Email);

        // Act
        using HttpResponseMessage response = await client.PutAsJsonAsync(MyPassword, new { currentPassword = "not-the-password", newPassword = NewPassword }).ConfigureAwait(false);

        // Assert: 409, not 401, which the portal reads as logged out
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        Assert.That(await CodeOfAsync(response).ConfigureAwait(false), Is.EqualTo("WrongPassword"));
        Assert.That(HashOf(factory, Email), Is.EqualTo(hashBefore));
    }

    [TestCase("1234567")]
    [TestCase("")]
    public async Task PutPassword_WithANewPasswordShorterThanEight_Returns400AndChangesNothing(string newPassword)
    {
        // Arrange: the rule of POST /accounts
        using var factory = new IdentityApiFactory();
        using HttpClient client = await LoggedInClientAsync(factory, Email).ConfigureAwait(false);
        string hashBefore = HashOf(factory, Email);

        // Act
        using HttpResponseMessage response = await client.PutAsJsonAsync(MyPassword, new { currentPassword = Password, newPassword }).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(HashOf(factory, Email), Is.EqualTo(hashBefore));
    }

    [Test]
    public async Task PutPassword_WithoutTheCurrentPassword_Returns400()
    {
        // Arrange
        using var factory = new IdentityApiFactory();
        using HttpClient client = await LoggedInClientAsync(factory, Email).ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await client.PutAsJsonAsync(MyPassword, new { newPassword = NewPassword }).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task PutPassword_ChangesOnlyTheTokensAccount_WhatEverTheBodySays()
    {
        // Arrange: two accounts, the token is Bo's, and the body names Anna's id
        using var factory = new IdentityApiFactory();
        using HttpClient anna = await LoggedInClientAsync(factory, Email).ConfigureAwait(false);
        using HttpClient bo = await LoggedInClientAsync(factory, "bo@fitlife.example").ConfigureAwait(false);
        string annasHash = HashOf(factory, Email);
        Guid annasId = factory.Repository.Accounts.Single(account => string.Equals(account.Email, Email, StringComparison.Ordinal)).Id;

        // Act
        using HttpResponseMessage response = await bo.PutAsJsonAsync(MyPassword, new { id = annasId, accountId = annasId, currentPassword = Password, newPassword = NewPassword }).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(HashOf(factory, Email), Is.EqualTo(annasHash), "Anna's password changed with Bo's token.");
        Assert.That(await LogInStatusAsync(bo, "bo@fitlife.example", NewPassword).ConfigureAwait(false), Is.EqualTo(HttpStatusCode.OK));
    }

    [TestCase(FitLifeRoles.Medlem)]
    [TestCase(FitLifeRoles.Traener)]
    [TestCase(FitLifeRoles.Admin)]
    public async Task PutPassword_WithAnyRole_Returns204(string role)
    {
        // Arrange: a token for the stored account with only this role
        using var factory = new IdentityApiFactory();
        var hasher = new Microsoft.AspNetCore.Identity.PasswordHasher<Account>();
        // ! PasswordHasher<TUser> doesn't read the user.
        var account = Account.Create(Email, hasher.HashPassword(null!, Password));
        await factory.Repository.AddAsync(account, CancellationToken.None).ConfigureAwait(false);
        using HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestTokens.For(account.Id.ToString(), role));

        // Act
        using HttpResponseMessage response = await client.PutAsJsonAsync(MyPassword, new { currentPassword = Password, newPassword = NewPassword }).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
    }

    [Test]
    public async Task PutPassword_WithoutAToken_Returns401()
    {
        // Arrange
        using var factory = new IdentityApiFactory();
        using HttpClient client = factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.PutAsJsonAsync(MyPassword, new { currentPassword = Password, newPassword = NewPassword }).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task PutPassword_LogLines_HaveNoPasswordOrHash()
    {
        // Arrange
        using var factory = new IdentityApiFactory();
        using HttpClient client = await LoggedInClientAsync(factory, Email).ConfigureAwait(false);
        string oldHash = HashOf(factory, Email);

        // Act: a wrong current password, then the right one
        using HttpResponseMessage wrong = await client.PutAsJsonAsync(MyPassword, new { currentPassword = "not-the-password", newPassword = NewPassword }).ConfigureAwait(false);
        using HttpResponseMessage right = await client.PutAsJsonAsync(MyPassword, new { currentPassword = Password, newPassword = NewPassword }).ConfigureAwait(false);

        // Assert
        Assert.That((wrong.StatusCode, right.StatusCode), Is.EqualTo((HttpStatusCode.Conflict, HttpStatusCode.NoContent)));
        string logs = string.Join('\n', factory.Logs.Lines);
        Assert.That(logs, Does.Not.Contain(Password).And.Not.Contain(NewPassword).And.Not.Contain("not-the-password"));
        Assert.That(logs, Does.Not.Contain(oldHash).And.Not.Contain(HashOf(factory, Email)));
    }

    // Creates the account with POST /accounts, and a Medlem token whose sub is its id. Not the app's own token: the app's clock
    // is fixed (IdentityApiFactory.Time), so its token has expired by the real clock that checks it
    private static async Task<HttpClient> LoggedInClientAsync(IdentityApiFactory factory, string email)
    {
        HttpClient client = factory.CreateClient();
        using HttpResponseMessage created = await client.PostAsJsonAsync(Accounts, new { email, password = Password }).ConfigureAwait(false);
        Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        Guid id = factory.Repository.Accounts.Single(account => string.Equals(account.Email, email, StringComparison.Ordinal)).Id;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestTokens.For(id.ToString(), FitLifeRoles.Medlem));
        return client;
    }

    private static async Task<HttpStatusCode> LogInStatusAsync(HttpClient client, string email, string password)
    {
        using HttpResponseMessage response = await client.PostAsJsonAsync(Tokens, new { email, password }).ConfigureAwait(false);
        return response.StatusCode;
    }

    private static string HashOf(IdentityApiFactory factory, string email)
    {
        return factory.Repository.Accounts.Single(account => string.Equals(account.Email, email, StringComparison.Ordinal)).PasswordHash;
    }

    private static async Task<string?> CodeOfAsync(HttpResponseMessage response)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        if (!body.RootElement.TryGetProperty("code", out JsonElement code))
        {
            return null;
        }

        return code.GetString();
    }
}
