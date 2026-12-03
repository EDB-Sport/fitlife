using IdentityService.Application;
using IdentityService.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace IdentityService.Tests.Application;

/// <summary>
/// Glemt adgangskode (#1097): an e-mail address with an account gets one Nulstillingslink by e-mail, an address without one gets
/// nothing, and a failed mail is logged but changes the answer in no way. Only the token's hash is stored.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // fresh mocks for every test, so no call counts carry over
public sealed class CreatePasswordResetLinkHandlerTests
{
    private const string Email = "anna@fitlife.example";

    private readonly Mock<IAccountRepository> _accounts = new();
    private readonly Mock<IPasswordResetLinkRepository> _links = new();
    private readonly Mock<IPasswordResetMailSender> _mail = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero));
    private readonly CapturingLogger _logger = new();

    [Test]
    public async Task Handle_ForAnAddressWithAnAccount_SendsOneMailWithALinkWhoseTokenOnlyTheStoredHashMatches()
    {
        // Arrange
        Account account = Stored(Email);
        PasswordResetLink? stored = null;
        _links.Setup(links => links.AddAsync(It.IsAny<PasswordResetLink>(), It.IsAny<CancellationToken>())).Callback<PasswordResetLink, CancellationToken>((link, _) => stored = link);
        string sent = string.Empty;
        _mail.Setup(mail => mail.SendAsync(Email, It.IsAny<string>(), It.IsAny<CancellationToken>())).Callback<string, string, CancellationToken>((_, link, _) => sent = link);

        // Act
        await Handler().HandleAsync(new CreatePasswordResetLinkCommand(Email), CancellationToken.None).ConfigureAwait(false);

        // Assert
        _mail.Verify(mail => mail.SendAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        Assert.That(sent, Has.Length.GreaterThanOrEqualTo(43).And.Match("^[A-Za-z0-9_-]+$"), "32 random bytes, base64url");
        Assert.That(stored?.TokenHash, Is.EqualTo(PasswordResetLink.HashToken(sent)));
        Assert.That(stored?.TokenHash, Does.Not.Contain(sent));
        Assert.That(stored?.AccountId, Is.EqualTo(account.Id));
        Assert.That(stored?.ExpiresAt, Is.EqualTo(_time.GetUtcNow() + PasswordResetLink.Lifetime));
    }

    [Test]
    public async Task Handle_TwiceForTheSameAddress_SendsTwoDifferentTokens()
    {
        // Arrange
        Stored(Email);
        var sent = new List<string>();
        _mail.Setup(mail => mail.SendAsync(Email, It.IsAny<string>(), It.IsAny<CancellationToken>())).Callback<string, string, CancellationToken>((_, link, _) => sent.Add(link));

        // Act
        await Handler().HandleAsync(new CreatePasswordResetLinkCommand(Email), CancellationToken.None).ConfigureAwait(false);
        await Handler().HandleAsync(new CreatePasswordResetLinkCommand(Email), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(sent, Has.Count.EqualTo(2));
        Assert.That(sent[0], Is.Not.EqualTo(sent[1]));
    }

    [Test]
    public async Task Handle_ForAnAddressWithoutAnAccount_SendsNothingAndStoresNothing()
    {
        // Act
        await Handler().HandleAsync(new CreatePasswordResetLinkCommand("nobody@fitlife.example"), CancellationToken.None).ConfigureAwait(false);

        // Assert
        _mail.Verify(mail => mail.SendAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _links.Verify(links => links.AddAsync(It.IsAny<PasswordResetLink>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task Handle_WhenTheMailFails_LogsAWarningWithTheAccountIdAndDoesNotThrow()
    {
        // Arrange: the answer must not tell who is a member, so a failed mail is not an error the caller sees
        Account account = Stored(Email);
        _mail.Setup(mail => mail.SendAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ThrowsAsync(new IOException("the mail server is down"));

        // Act: throws nothing
        await Handler().HandleAsync(new CreatePasswordResetLinkCommand(Email), CancellationToken.None).ConfigureAwait(false);

        // Assert
        LogLine warning = _logger.Lines.Single(line => line.Level == LogLevel.Warning);
        Assert.That(warning.Text, Does.Contain(account.Id.ToString()));
        Assert.That(warning.Exception, Is.TypeOf<IOException>());
    }

    [Test]
    public async Task Handle_LogsTheSentLink_WithTheAccountIdOnly_NeverTheTokenOrTheAddress()
    {
        // Arrange
        Account account = Stored(Email);
        string sent = string.Empty;
        _mail.Setup(mail => mail.SendAsync(Email, It.IsAny<string>(), It.IsAny<CancellationToken>())).Callback<string, string, CancellationToken>((_, link, _) => sent = link);

        // Act
        await Handler().HandleAsync(new CreatePasswordResetLinkCommand(Email), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(_logger.Lines.Select(line => line.Level), Is.EqualTo(new[] { LogLevel.Information }));
        Assert.That(_logger.Lines[0].Text, Does.Contain(account.Id.ToString()));
        Assert.That(_logger.Lines[0].Text, Does.Not.Contain(sent).And.Not.Contain(Email));
    }

    private CreatePasswordResetLinkHandler Handler()
    {
        return new CreatePasswordResetLinkHandler(_accounts.Object, _links.Object, _mail.Object, _time, _logger);
    }

    private Account Stored(string email)
    {
        var account = Account.Create(email, "made-up-hash");
        _accounts.Setup(accounts => accounts.FindByEmailAsync(email, It.IsAny<CancellationToken>())).ReturnsAsync(account);
        return account;
    }

    private sealed record LogLine(LogLevel Level, string Text, Exception? Exception);

    // Every line with its level, and its text with the values of every property, so a token in any of them shows
    private sealed class CapturingLogger : ILogger<CreatePasswordResetLinkHandler>
    {
        public List<LogLine> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return true;
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            string values = string.Empty;
            if (state is IEnumerable<KeyValuePair<string, object?>> properties)
            {
                values = string.Join(' ', properties.Select(property => $"{property.Key}={property.Value}"));
            }

            Lines.Add(new LogLine(logLevel, $"{formatter(state, exception)} {values}", exception));
        }
    }
}
