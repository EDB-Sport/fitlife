using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using IdentityService.Domain;

namespace IdentityService.IntegrationTests.Accounts;

/// <summary>
/// Glemt adgangskode (#1097): <c>POST /password-reset</c> mails a Nulstillingslink when an account has the address, and answers
/// 202 either way; <c>POST /password-reset/confirm</c> sets a new password with the link's token, once, within its hour. Both
/// are open: the person has no token. The mail sender is faked (<see cref="RecordingPasswordResetMailSender"/>).
/// </summary>
public sealed class PasswordResetApiTests
{
    private const string Email = "anna@fitlife.example";
    private const string Password = "made-up-password-1";
    private const string NewPassword = "made-up-password-2";

    private static readonly Uri Accounts = new("/accounts", UriKind.Relative);
    private static readonly Uri Tokens = new("/tokens", UriKind.Relative);
    private static readonly Uri PasswordReset = new("/password-reset", UriKind.Relative);
    private static readonly Uri Confirm = new("/password-reset/confirm", UriKind.Relative);

    [Test]
    public async Task PostPasswordReset_ForAnAddressWithAnAccount_Returns202AndMailsOneLinkToIt()
    {
        // Arrange
        using var factory = new IdentityApiFactory();
        using HttpClient client = await ClientWithAccountAsync(factory).ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await client.PostAsJsonAsync(PasswordReset, new { email = Email }).ConfigureAwait(false);

        // Assert: the mail is sent after the answer
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));
        await factory.Mail.WaitForMailsAsync(1).ConfigureAwait(false);
        Assert.That(factory.Mail.Mails.Select(mail => mail.Email), Is.EqualTo(new[] { Email }));
        Assert.That(factory.Links.Links.Single().TokenHash, Is.EqualTo(PasswordResetLink.HashToken(factory.Mail.Mails.Single().Token)));
    }

    [Test]
    public async Task PostPasswordReset_ForAnAddressWithoutAnAccount_AnswersTheSameAndMailsNothing()
    {
        // Arrange
        using var factory = new IdentityApiFactory();
        using HttpClient client = await ClientWithAccountAsync(factory).ConfigureAwait(false);

        // Act: the address without an account first; the one with an account, to compare with, is handled after it (in order)
        using HttpResponseMessage unknown = await client.PostAsJsonAsync(PasswordReset, new { email = "nobody@fitlife.example" }).ConfigureAwait(false);
        using HttpResponseMessage known = await client.PostAsJsonAsync(PasswordReset, new { email = Email }).ConfigureAwait(false);
        await factory.Mail.WaitForMailsAsync(1).ConfigureAwait(false);

        // Assert: nobody can tell from the answer who is a member
        Assert.That(unknown.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));
        Assert.That(await unknown.Content.ReadAsStringAsync().ConfigureAwait(false), Is.EqualTo(await known.Content.ReadAsStringAsync().ConfigureAwait(false)));
        Assert.That(factory.Mail.Mails.Select(mail => mail.Email), Is.EqualTo(new[] { Email }), "Only the address with an account gets a mail.");
    }

    [Test]
    public async Task PostPasswordReset_WhileTheMailServerHoldsTheMail_Returns202WithoutWaitingForIt()
    {
        // Arrange: a mail server that doesn't answer; an answer that waited for it would take longer only for a member
        using var factory = new IdentityApiFactory();
        using HttpClient client = await ClientWithAccountAsync(factory).ConfigureAwait(false);
        factory.Mail.Hold();
        try
        {
            // Act
            using HttpResponseMessage response = await client.PostAsJsonAsync(PasswordReset, new { email = Email }).WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);

            // Assert
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));
            Assert.That(factory.Mail.Mails, Is.Empty, "The mail is still held.");
        }
        finally
        {
            factory.Mail.Release();
        }
    }

    [Test]
    public async Task PostConfirm_WithTheMailedToken_Returns204AndTheNewPasswordLogsIn()
    {
        // Arrange
        using var factory = new IdentityApiFactory();
        using HttpClient client = await ClientWithAccountAsync(factory).ConfigureAwait(false);
        string token = await MailedTokenAsync(factory, client).ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await client.PostAsJsonAsync(Confirm, new { token, newPassword = NewPassword }).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(await LogInStatusAsync(client, NewPassword).ConfigureAwait(false), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await LogInStatusAsync(client, Password).ConfigureAwait(false), Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task PostConfirm_WithATokenUsedBefore_Returns400LinkAlreadyUsedAndChangesNothing()
    {
        // Arrange
        using var factory = new IdentityApiFactory();
        using HttpClient client = await ClientWithAccountAsync(factory).ConfigureAwait(false);
        string token = await MailedTokenAsync(factory, client).ConfigureAwait(false);
        using HttpResponseMessage first = await client.PostAsJsonAsync(Confirm, new { token, newPassword = NewPassword }).ConfigureAwait(false);
        string hashBefore = HashOf(factory);

        // Act
        using HttpResponseMessage second = await client.PostAsJsonAsync(Confirm, new { token, newPassword = "made-up-password-3" }).ConfigureAwait(false);

        // Assert
        Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        await AssertProblemAsync(second, "LinkAlreadyUsed").ConfigureAwait(false);
        Assert.That(HashOf(factory), Is.EqualTo(hashBefore));
    }

    [Test]
    public async Task PostConfirm_WithAnUnknownToken_Returns400UnknownLink()
    {
        // Arrange
        using var factory = new IdentityApiFactory();
        using HttpClient client = await ClientWithAccountAsync(factory).ConfigureAwait(false);
        string hashBefore = HashOf(factory);

        // Act
        using HttpResponseMessage response = await client.PostAsJsonAsync(Confirm, new { token = "no-such-token", newPassword = NewPassword }).ConfigureAwait(false);

        // Assert
        await AssertProblemAsync(response, "UnknownLink").ConfigureAwait(false);
        Assert.That(HashOf(factory), Is.EqualTo(hashBefore));
    }

    [Test]
    public async Task PostConfirm_AfterTheLinksHour_Returns400LinkExpiredAndChangesNothing()
    {
        // Arrange
        using var factory = new IdentityApiFactory();
        using HttpClient client = await ClientWithAccountAsync(factory).ConfigureAwait(false);
        string token = await MailedTokenAsync(factory, client).ConfigureAwait(false);
        string hashBefore = HashOf(factory);
        factory.Time.Advance(PasswordResetLink.Lifetime);

        // Act
        using HttpResponseMessage response = await client.PostAsJsonAsync(Confirm, new { token, newPassword = NewPassword }).ConfigureAwait(false);

        // Assert
        await AssertProblemAsync(response, "LinkExpired").ConfigureAwait(false);
        Assert.That(HashOf(factory), Is.EqualTo(hashBefore));
    }

    [TestCase("1234567")]
    [TestCase("")]
    public async Task PostConfirm_WithANewPasswordShorterThanEight_Returns400PasswordTooShortAndTheLinkStillWorks(string newPassword)
    {
        // Arrange: the rule of POST /accounts
        using var factory = new IdentityApiFactory();
        using HttpClient client = await ClientWithAccountAsync(factory).ConfigureAwait(false);
        string token = await MailedTokenAsync(factory, client).ConfigureAwait(false);
        string hashBefore = HashOf(factory);

        // Act
        using HttpResponseMessage response = await client.PostAsJsonAsync(Confirm, new { token, newPassword }).ConfigureAwait(false);

        // Assert
        await AssertProblemAsync(response, "PasswordTooShort").ConfigureAwait(false);
        Assert.That(HashOf(factory), Is.EqualTo(hashBefore));
        using HttpResponseMessage retry = await client.PostAsJsonAsync(Confirm, new { token, newPassword = NewPassword }).ConfigureAwait(false);
        Assert.That(retry.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
    }

    [Test]
    public async Task PasswordReset_LogLines_HaveNoTokenPasswordOrAddress()
    {
        // Arrange: only the lines after POST /accounts count, which logs its own request
        using var factory = new IdentityApiFactory();
        using HttpClient client = await ClientWithAccountAsync(factory).ConfigureAwait(false);
        int linesBefore = factory.Logs.Lines.Count();

        // Act: a request for an address without an account, and a link mailed (handled after it, in order) and used
        using HttpResponseMessage unknown = await client.PostAsJsonAsync(PasswordReset, new { email = "nobody@fitlife.example" }).ConfigureAwait(false);
        string token = await MailedTokenAsync(factory, client).ConfigureAwait(false);
        using HttpResponseMessage confirmed = await client.PostAsJsonAsync(Confirm, new { token, newPassword = NewPassword }).ConfigureAwait(false);

        // Assert
        Assert.That((unknown.StatusCode, confirmed.StatusCode), Is.EqualTo((HttpStatusCode.Accepted, HttpStatusCode.NoContent)));
        string logs = string.Join('\n', factory.Logs.Lines.Skip(linesBefore));
        Assert.That(logs, Does.Contain("PasswordReset"), "The tests read the request's log lines.");
        Assert.That(logs, Does.Not.Contain(token).And.Not.Contain(NewPassword));
        Assert.That(logs, Does.Not.Contain(Email).And.Not.Contain("nobody@fitlife.example"));
    }

    // Creates Anna's account with POST /accounts. The client has no token: both endpoints are open
    private static async Task<HttpClient> ClientWithAccountAsync(IdentityApiFactory factory)
    {
        HttpClient client = factory.CreateClient();
        using HttpResponseMessage created = await client.PostAsJsonAsync(Accounts, new { email = Email, password = Password }).ConfigureAwait(false);
        Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        return client;
    }

    private static async Task<string> MailedTokenAsync(IdentityApiFactory factory, HttpClient client)
    {
        int mailsBefore = factory.Mail.Mails.Count;
        using HttpResponseMessage response = await client.PostAsJsonAsync(PasswordReset, new { email = Email }).ConfigureAwait(false);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));
        await factory.Mail.WaitForMailsAsync(mailsBefore + 1).ConfigureAwait(false);
        return factory.Mail.Mails.Last().Token;
    }

    private static async Task<HttpStatusCode> LogInStatusAsync(HttpClient client, string password)
    {
        using HttpResponseMessage response = await client.PostAsJsonAsync(Tokens, new { email = Email, password }).ConfigureAwait(false);
        return response.StatusCode;
    }

    private static string HashOf(IdentityApiFactory factory)
    {
        return factory.Repository.Accounts.Single(account => string.Equals(account.Email, Email, StringComparison.Ordinal)).PasswordHash;
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, string code)
    {
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.That(body.RootElement.TryGetProperty("code", out JsonElement value), Is.True, "The problem has a code.");
        Assert.That(value.GetString(), Is.EqualTo(code));
    }
}
