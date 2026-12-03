using IdentityService.Application;
using IdentityService.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Moq;

namespace IdentityService.Tests.Application;

/// <summary>
/// A logged-in person changes their own password (#1195): the right current password stores the new hash, a wrong one changes
/// nothing. Neither password is ever logged (TEAM003).
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // fresh mocks for every test, so no call counts carry over
public sealed class ChangePasswordHandlerTests
{
    private const string CurrentPassword = "made-up-password-1";
    private const string NewPassword = "made-up-password-2";

    private readonly PasswordHasher<Account> _hasher = new();
    private readonly Mock<IAccountRepository> _repository = new();
    private readonly CapturingLogger _logger = new();

    [SetUp]
    public void EverySaveFindsTheAccount()
    {
        _repository.Setup(accounts => accounts.SavePasswordHashAsync(It.IsAny<Account>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
    }

    [Test]
    public async Task Handle_WithTheRightCurrentPassword_StoresTheHashOfTheNewOne()
    {
        // Arrange
        Account account = Stored(CurrentPassword);

        // Act
        ChangePasswordOutcome outcome = await Handler().HandleAsync(new ChangePasswordCommand(account.Id, CurrentPassword, NewPassword), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(outcome, Is.EqualTo(ChangePasswordOutcome.Changed));
        _repository.Verify(
            accounts => accounts.SavePasswordHashAsync(It.Is<Account>(saved => saved.Id == account.Id && Matches(saved, NewPassword) && !Matches(saved, CurrentPassword)), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Test]
    public async Task Handle_WithAWrongCurrentPassword_ChangesNothing()
    {
        // Arrange
        Account account = Stored(CurrentPassword);
        string hashBefore = account.PasswordHash;

        // Act
        ChangePasswordOutcome outcome = await Handler().HandleAsync(new ChangePasswordCommand(account.Id, "not-the-password", NewPassword), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(outcome, Is.EqualTo(ChangePasswordOutcome.WrongPassword));
        Assert.That(account.PasswordHash, Is.EqualTo(hashBefore));
        _repository.Verify(accounts => accounts.SavePasswordHashAsync(It.IsAny<Account>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task Handle_ForAnUnknownAccount_SaysNotFound()
    {
        // Act
        ChangePasswordOutcome outcome = await Handler().HandleAsync(new ChangePasswordCommand(Guid.NewGuid(), CurrentPassword, NewPassword), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(outcome, Is.EqualTo(ChangePasswordOutcome.AccountNotFound));
        _repository.Verify(accounts => accounts.SavePasswordHashAsync(It.IsAny<Account>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task Handle_WhenTheAccountIsGoneBeforeTheSave_SaysNotFound()
    {
        // Arrange
        Account account = Stored(CurrentPassword);
        _repository.Setup(accounts => accounts.SavePasswordHashAsync(It.IsAny<Account>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);

        // Act
        ChangePasswordOutcome outcome = await Handler().HandleAsync(new ChangePasswordCommand(account.Id, CurrentPassword, NewPassword), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(outcome, Is.EqualTo(ChangePasswordOutcome.AccountNotFound));
    }

    [Test]
    public async Task Handle_LogsTheChangeAndTheWrongPassword_WithTheAccountIdOnly()
    {
        // Arrange
        Account account = Stored(CurrentPassword);

        // Act
        await Handler().HandleAsync(new ChangePasswordCommand(account.Id, "not-the-password", NewPassword), CancellationToken.None).ConfigureAwait(false);
        await Handler().HandleAsync(new ChangePasswordCommand(account.Id, CurrentPassword, NewPassword), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(_logger.Lines.Select(line => line.Level), Is.EqualTo(new[] { LogLevel.Warning, LogLevel.Information }));
        Assert.That(_logger.Lines.Select(line => line.Text), Is.All.Contains(account.Id.ToString()));
        string everything = string.Join('\n', _logger.Lines.Select(line => line.Text));
        Assert.That(everything, Does.Not.Contain(CurrentPassword).And.Not.Contain(NewPassword).And.Not.Contain("not-the-password").And.Not.Contain(account.PasswordHash));
    }

    private ChangePasswordHandler Handler()
    {
        return new ChangePasswordHandler(_repository.Object, _hasher, _logger);
    }

    private Account Stored(string password)
    {
        // ! PasswordHasher<TUser> doesn't read the user.
        var account = Account.Create("anna@fitlife.example", _hasher.HashPassword(null!, password));
        _repository.Setup(accounts => accounts.FindByIdAsync(account.Id, It.IsAny<CancellationToken>())).ReturnsAsync(account);
        return account;
    }

    private bool Matches(Account account, string password)
    {
        return _hasher.VerifyHashedPassword(account, account.PasswordHash, password) != PasswordVerificationResult.Failed;
    }

    private sealed record LogLine(LogLevel Level, string Text);

    // Every line with its level, and its text with the values of every property, so a password in any of them shows
    private sealed class CapturingLogger : ILogger<ChangePasswordHandler>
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

            Lines.Add(new LogLine(logLevel, $"{formatter(state, exception)} {values}"));
        }
    }
}
