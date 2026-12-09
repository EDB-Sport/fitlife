using IdentityService.Application;
using IdentityService.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace IdentityService.Tests.Application;

/// <summary>
/// A Nulstillingslink sets a new password (#1097): once, within its hour, and only with a password that keeps the rule of
/// <c>POST /accounts</c> (at least 8 characters). Every other case changes nothing and names why.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // fresh mocks for every test, so no call counts carry over
public sealed class ResetPasswordHandlerTests
{
    private const string Token = "made-up-token-made-up-token-made-up-token-1";
    private const string OldPassword = "made-up-password-1";
    private const string NewPassword = "made-up-password-2";

    private readonly PasswordHasher<Account> _hasher = new();
    private readonly Mock<IAccountRepository> _accounts = new();
    private readonly Mock<IPasswordResetLinkRepository> _links = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero));

    [SetUp]
    public void EverySaveFindsItsDocument()
    {
        _accounts.Setup(accounts => accounts.SavePasswordHashAsync(It.IsAny<Account>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _links.Setup(links => links.SaveUsedAsync(It.IsAny<PasswordResetLink>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
    }

    [Test]
    public async Task Handle_WithAnUnusedLinkWithinItsHour_StoresTheHashOfTheNewPasswordAndUsesTheLink()
    {
        // Arrange
        Account account = StoredAccount();
        PasswordResetLink link = StoredLink(account);

        // Act
        ResetPasswordOutcome outcome = await Handler().HandleAsync(new ResetPasswordCommand(Token, NewPassword), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(outcome, Is.EqualTo(ResetPasswordOutcome.PasswordReset));
        _links.Verify(links => links.SaveUsedAsync(It.Is<PasswordResetLink>(saved => saved.Id == link.Id && saved.UsedAt == _time.GetUtcNow()), It.IsAny<CancellationToken>()), Times.Once);
        _accounts.Verify(
            accounts => accounts.SavePasswordHashAsync(It.Is<Account>(saved => saved.Id == account.Id && Matches(saved, NewPassword) && !Matches(saved, OldPassword)), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Test]
    public async Task Handle_WithAnUnknownToken_SaysUnknownLinkAndChangesNothing()
    {
        // Arrange
        StoredLink(StoredAccount());

        // Act
        ResetPasswordOutcome outcome = await Handler().HandleAsync(new ResetPasswordCommand("another-token", NewPassword), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(outcome, Is.EqualTo(ResetPasswordOutcome.UnknownLink));
        NothingSaved();
    }

    [Test]
    public async Task Handle_WithAUsedLink_SaysLinkAlreadyUsedAndChangesNothing()
    {
        // Arrange
        PasswordResetLink link = StoredLink(StoredAccount());
        link.Use(_time.GetUtcNow());

        // Act
        ResetPasswordOutcome outcome = await Handler().HandleAsync(new ResetPasswordCommand(Token, NewPassword), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(outcome, Is.EqualTo(ResetPasswordOutcome.LinkAlreadyUsed));
        NothingSaved();
    }

    [Test]
    public async Task Handle_WhenAnotherRequestUsedTheLinkFirst_SaysLinkAlreadyUsedAndKeepsThePassword()
    {
        // Arrange: both requests read the link unused, and only one of them may store it used
        StoredLink(StoredAccount());
        _links.Setup(links => links.SaveUsedAsync(It.IsAny<PasswordResetLink>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);

        // Act
        ResetPasswordOutcome outcome = await Handler().HandleAsync(new ResetPasswordCommand(Token, NewPassword), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(outcome, Is.EqualTo(ResetPasswordOutcome.LinkAlreadyUsed));
        _accounts.Verify(accounts => accounts.SavePasswordHashAsync(It.IsAny<Account>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task Handle_WithAnExpiredLink_SaysLinkExpiredAndChangesNothing()
    {
        // Arrange
        StoredLink(StoredAccount());
        _time.Advance(PasswordResetLink.Lifetime);

        // Act
        ResetPasswordOutcome outcome = await Handler().HandleAsync(new ResetPasswordCommand(Token, NewPassword), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(outcome, Is.EqualTo(ResetPasswordOutcome.LinkExpired));
        NothingSaved();
    }

    [TestCase("1234567")]
    [TestCase("")]
    public async Task Handle_WithAPasswordShorterThanEight_SaysPasswordTooShortAndLeavesTheLinkUnused(string newPassword)
    {
        // Arrange: the rule of POST /accounts; the person can try again with the same link
        PasswordResetLink link = StoredLink(StoredAccount());

        // Act
        ResetPasswordOutcome outcome = await Handler().HandleAsync(new ResetPasswordCommand(Token, newPassword), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(outcome, Is.EqualTo(ResetPasswordOutcome.PasswordTooShort));
        Assert.That(link.UsedAt, Is.Null);
        NothingSaved();
    }

    [Test]
    public async Task Handle_WithAPasswordOfExactlyEight_ResetsIt()
    {
        // Arrange
        StoredLink(StoredAccount());

        // Act
        ResetPasswordOutcome outcome = await Handler().HandleAsync(new ResetPasswordCommand(Token, "12345678"), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(outcome, Is.EqualTo(ResetPasswordOutcome.PasswordReset));
    }

    [Test]
    public async Task Handle_WhenTheAccountIsGone_SaysUnknownLink()
    {
        // Arrange: a link whose account no longer exists sets nothing
        StoredLink(Account.Create("gone@fitlife.example", "made-up-hash"));

        // Act
        ResetPasswordOutcome outcome = await Handler().HandleAsync(new ResetPasswordCommand(Token, NewPassword), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(outcome, Is.EqualTo(ResetPasswordOutcome.UnknownLink));
        _accounts.Verify(accounts => accounts.SavePasswordHashAsync(It.IsAny<Account>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private ResetPasswordHandler Handler()
    {
        return new ResetPasswordHandler(_accounts.Object, _links.Object, _hasher, _time, NullLogger<ResetPasswordHandler>.Instance);
    }

    private Account StoredAccount()
    {
        // ! PasswordHasher<TUser> doesn't read the user.
        var account = Account.Create("anna@fitlife.example", _hasher.HashPassword(null!, OldPassword));
        _accounts.Setup(accounts => accounts.FindByIdAsync(account.Id, It.IsAny<CancellationToken>())).ReturnsAsync(account);
        return account;
    }

    private PasswordResetLink StoredLink(Account account)
    {
        var link = PasswordResetLink.Create(account.Id, Token, _time.GetUtcNow());
        _links.Setup(links => links.FindByTokenHashAsync(PasswordResetLink.HashToken(Token), It.IsAny<CancellationToken>())).ReturnsAsync(link);
        return link;
    }

    private void NothingSaved()
    {
        _links.Verify(links => links.SaveUsedAsync(It.IsAny<PasswordResetLink>(), It.IsAny<CancellationToken>()), Times.Never);
        _accounts.Verify(accounts => accounts.SavePasswordHashAsync(It.IsAny<Account>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private bool Matches(Account account, string password)
    {
        return _hasher.VerifyHashedPassword(account, account.PasswordHash, password) != PasswordVerificationResult.Failed;
    }
}
