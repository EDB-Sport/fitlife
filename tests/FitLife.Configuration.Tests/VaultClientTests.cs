using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Time.Testing;

using static FitLife.Configuration.Tests.VaultTestSupport;

namespace FitLife.Configuration.Tests;

/// <summary>VaultClient reads the secret, tries again while Vault is starting, and gives up after Vault:WaitSeconds (#17).</summary>
public sealed class VaultClientTests
{
    [Test]
    public void AddVaultAsync_WhenVaultRefusesTheToken_ThrowsAtOnceWithTheStatusAndPathButNotTheToken()
    {
        // Arrange
        using var vault = new FakeVault(_ => Answer(HttpStatusCode.Forbidden, """{ "errors": ["permission denied"] }"""));
        using ConfigurationManager configuration = VaultSettings();
        var time = new FakeTimeProvider();

        // Act
        InvalidOperationException? exception = Assert.ThrowsAsync<InvalidOperationException>(async () => await configuration.AddVaultAsync(vault, time).ConfigureAwait(false));

        // Assert
        Assert.That(exception?.Message, Does.Contain("403").And.Contain("secret/booking-svc"));
        Assert.That(exception?.Message, Does.Not.Contain("root-token"));
        Assert.That(vault.Requests, Has.Count.EqualTo(1));
    }

    // Compose and Azure start Vault and the service together, and Vault is seeded a few seconds later
    [TestCase(HttpStatusCode.NotFound)]
    [TestCase(HttpStatusCode.ServiceUnavailable)]
    public async Task AddVaultAsync_WhileTheSecretIsNotThereYet_TriesAgainUntilItIs(HttpStatusCode notYet)
    {
        // Arrange
        int attempts = 0;
        using var vault = new FakeVault(_ =>
        {
            attempts++;
            if (attempts < 4)
            {
                return Answer(notYet);
            }

            return Answer(HttpStatusCode.OK, SecretJson);
        });
        using ConfigurationManager configuration = VaultSettings();
        var time = new FakeTimeProvider();

        // Act
        await RunWithClockAsync(configuration.AddVaultAsync(vault, time), time, vault).ConfigureAwait(false);

        // Assert
        Assert.That(configuration["MongoDb:Password"], Is.EqualTo("db-secret"));
        Assert.That(vault.Requests, Has.Count.EqualTo(4));
    }

    [Test]
    public async Task AddVaultAsync_WhileVaultDoesNotAnswer_TriesAgainUntilItDoes()
    {
        // Arrange
        int attempts = 0;
        using var vault = new FakeVault(_ =>
        {
            attempts++;
            if (attempts < 3)
            {
                throw new HttpRequestException("Connection refused (vault:8200)");
            }

            return Answer(HttpStatusCode.OK, SecretJson);
        });
        using ConfigurationManager configuration = VaultSettings();
        var time = new FakeTimeProvider();

        // Act
        await RunWithClockAsync(configuration.AddVaultAsync(vault, time), time, vault).ConfigureAwait(false);

        // Assert
        Assert.That(configuration["MongoDb:Password"], Is.EqualTo("db-secret"));
    }

    // One silent attempt is cut off after a few seconds, so a slow Vault still gets several tries inside Vault:WaitSeconds
    [Test]
    public async Task AddVaultAsync_WhenAnAttemptGetsNoAnswer_TriesAgainWithinVaultWaitSeconds()
    {
        // Arrange: Vault accepts the first request and answers the second
        using var vault = new FakeVault(_ => Answer(HttpStatusCode.OK, SecretJson), hangFrom: 1, hangUntil: 1);
        using ConfigurationManager configuration = VaultSettings();
        configuration["Vault:WaitSeconds"] = "60";
        var time = new FakeTimeProvider();
        DateTimeOffset start = time.GetUtcNow();

        // Act
        await RunWithClockAsync(configuration.AddVaultAsync(vault, time), time, vault).ConfigureAwait(false);

        // Assert
        Assert.That(configuration["MongoDb:Password"], Is.EqualTo("db-secret"));
        Assert.That(vault.Requests, Has.Count.EqualTo(2));
        // The fake clock moves in 1 s steps: without the cut-off, attempt 1 would take the whole 60 s
        Assert.That(time.GetUtcNow() - start, Is.LessThanOrEqualTo(TimeSpan.FromSeconds(8)));
    }

    [Test]
    public void AddVaultAsync_WhenTheSecretNeverComes_GivesUpAfterVaultWaitSeconds()
    {
        // Arrange
        using var vault = new FakeVault(_ => Answer(HttpStatusCode.NotFound));
        using ConfigurationManager configuration = VaultSettings();
        configuration["Vault:WaitSeconds"] = "10";
        var time = new FakeTimeProvider();
        DateTimeOffset start = time.GetUtcNow();

        // Act
        InvalidOperationException? exception = Assert.ThrowsAsync<InvalidOperationException>(
            async () => await RunWithClockAsync(configuration.AddVaultAsync(vault, time), time, vault).ConfigureAwait(false));

        // Assert
        Assert.That(exception?.Message, Does.Contain("404").And.Contain("10 s"));
        Assert.That(time.GetUtcNow() - start, Is.GreaterThanOrEqualTo(TimeSpan.FromSeconds(10)).And.LessThan(TimeSpan.FromSeconds(12)));
        Assert.That(vault.Requests, Has.Count.GreaterThan(1));
    }

    [Test]
    public void AddVaultAsync_WhenVaultAcceptsButNeverAnswers_GivesUpAfterVaultWaitSeconds()
    {
        // Arrange
        using var vault = new FakeVault(_ => Answer(HttpStatusCode.OK, SecretJson), hangFrom: 1);
        using ConfigurationManager configuration = VaultSettings();
        configuration["Vault:WaitSeconds"] = "7";
        var time = new FakeTimeProvider();
        DateTimeOffset start = time.GetUtcNow();

        // Act
        InvalidOperationException? exception = Assert.ThrowsAsync<InvalidOperationException>(
            async () => await RunWithClockAsync(configuration.AddVaultAsync(vault, time), time, vault).ConfigureAwait(false));

        // Assert
        Assert.That(exception?.Message, Does.Contain("no answer").And.Contain("7 s"));
        // Without the cap on the time left, attempt 2 would run 6-11 s. The fake clock moves in 1 s steps, hence 8.
        Assert.That(time.GetUtcNow() - start, Is.LessThanOrEqualTo(TimeSpan.FromSeconds(8)));
        Assert.That(vault.Requests, Has.Count.GreaterThan(1));
    }

    [Test]
    public void AddVaultAsync_WhenTheTimeRunsOutDuringThePause_DoesNotStartAnotherAttempt()
    {
        // Arrange: the first answer is fast (503), and Vault would hang on any later request
        using var vault = new FakeVault(_ => Answer(HttpStatusCode.ServiceUnavailable), hangFrom: 2);
        using ConfigurationManager configuration = VaultSettings();
        configuration["Vault:WaitSeconds"] = "1";
        var time = new FakeTimeProvider();
        DateTimeOffset start = time.GetUtcNow();

        // Act
        InvalidOperationException? exception = Assert.ThrowsAsync<InvalidOperationException>(
            async () => await RunWithClockAsync(configuration.AddVaultAsync(vault, time), time, vault).ConfigureAwait(false));

        // Assert
        Assert.That(exception?.Message, Does.Contain("503").And.Contain("1 s"));
        Assert.That(vault.Requests, Has.Count.EqualTo(1));
        Assert.That(time.GetUtcNow() - start, Is.LessThanOrEqualTo(TimeSpan.FromSeconds(1)));
    }

    [Test]
    public async Task AddVaultAsync_WhenStoppedByCancellation_StopsWaiting()
    {
        // Arrange: Vault never has the secret, and the wait is long
        using var vault = new FakeVault(_ => Answer(HttpStatusCode.NotFound));
        using ConfigurationManager configuration = VaultSettings();
        configuration["Vault:WaitSeconds"] = "60";
        var time = new FakeTimeProvider();
        using var stopping = new CancellationTokenSource();

        // Act: let it retry a few times, then stop it
        Exception? stopped = await StopAfterRetriesAsync(
            configuration.AddVaultAsync(vault, time, stopping.Token), time, vault, stopping).ConfigureAwait(false);

        // Assert: it stops, instead of waiting out the rest of Vault:WaitSeconds
        Assert.That(stopped, Is.InstanceOf<OperationCanceledException>());
    }
}
