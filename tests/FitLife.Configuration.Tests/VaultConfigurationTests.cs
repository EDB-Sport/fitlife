using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Time.Testing;

using static FitLife.Configuration.Tests.VaultTestSupport;

namespace FitLife.Configuration.Tests;

/// <summary>AddVaultAsync loads a service's secret from Vault's KV v2 engine into IConfiguration (#17, course rule #9).</summary>
public sealed class VaultConfigurationTests
{
    [Test]
    public async Task AddVaultAsync_WithoutAnAddress_LoadsNothingAndSendsNoRequest()
    {
        // Arrange
        using var vault = new FakeVault(_ => Answer(HttpStatusCode.OK, SecretJson));
        using ConfigurationManager configuration = Settings(("Vault:Path", "booking-svc"));

        // Act
        await configuration.AddVaultAsync(vault).ConfigureAwait(false);

        // Assert
        Assert.That(vault.Requests, Is.Empty);
        Assert.That(configuration["MongoDb:Password"], Is.Null);
    }

    [TestCase("")]
    [TestCase("   ")]
    public async Task AddVaultAsync_WithABlankAddress_LoadsNothingAndSendsNoRequest(string address)
    {
        // Arrange
        using var vault = new FakeVault(_ => Answer(HttpStatusCode.OK, SecretJson));
        using ConfigurationManager configuration = Settings(
            ("Vault:Address", address), ("Vault:Token", "root-token"), ("Vault:Path", "booking-svc"));

        // Act
        await configuration.AddVaultAsync(vault).ConfigureAwait(false);

        // Assert
        Assert.That(vault.Requests, Is.Empty);
        Assert.That(configuration["MongoDb:Password"], Is.Null);
    }

    [Test]
    public async Task AddVaultAsync_WithAnAddress_ReadsTheSecretAsConfigurationKeys()
    {
        // Arrange
        using var vault = new FakeVault(_ => Answer(HttpStatusCode.OK, SecretJson));
        using ConfigurationManager configuration = VaultSettings();

        // Act
        await configuration.AddVaultAsync(vault).ConfigureAwait(false);

        // Assert
        Assert.That(configuration["MongoDb:Password"], Is.EqualTo("db-secret"));
        Assert.That(configuration["RabbitMq:Username"], Is.EqualTo("fitlife"));
        Assert.That(configuration.GetSection("Jwt")["SigningKey"], Is.EqualTo("signing-key"));
        Assert.That(configuration["metadata:version"], Is.Null);
    }

    [Test]
    public async Task AddVaultAsync_WithAnAddress_GetsTheSecretWithTheToken()
    {
        // Arrange
        using var vault = new FakeVault(_ => Answer(HttpStatusCode.OK, SecretJson));
        using ConfigurationManager configuration = VaultSettings();

        // Act
        await configuration.AddVaultAsync(vault).ConfigureAwait(false);

        // Assert
        Assert.That(vault.Requests, Has.Count.EqualTo(1));
        Assert.That(vault.Requests.First().Method, Is.EqualTo(HttpMethod.Get));
        Assert.That(vault.Requests.First().Uri, Is.EqualTo(new Uri("http://vault:8200/v1/secret/data/booking-svc")));
        Assert.That(vault.Requests.First().Token, Is.EqualTo("root-token"));
    }

    [TestCase("http://vault:8200/", "secret", "http://vault:8200/v1/secret/data/booking-svc")]
    [TestCase("http://vault:8200/proxy", "kv", "http://vault:8200/proxy/v1/kv/data/booking-svc")]
    public async Task AddVaultAsync_WithAMountOrAPathInTheAddress_BuildsTheSecretUrl(string address, string mount, string expected)
    {
        // Arrange
        using var vault = new FakeVault(_ => Answer(HttpStatusCode.OK, SecretJson));
        using ConfigurationManager configuration = Settings(
            ("Vault:Address", address), ("Vault:Token", "root-token"), ("Vault:Mount", mount), ("Vault:Path", "booking-svc"));

        // Act
        await configuration.AddVaultAsync(vault).ConfigureAwait(false);

        // Assert
        Assert.That(vault.Requests.First().Uri, Is.EqualTo(new Uri(expected)));
    }

    [TestCase("")]
    [TestCase("   ")]
    public async Task AddVaultAsync_WithABlankMount_ReadsFromTheSecretMount(string mount)
    {
        // Arrange
        using var vault = new FakeVault(_ => Answer(HttpStatusCode.OK, SecretJson));
        using ConfigurationManager configuration = Settings(
            ("Vault:Address", "http://vault:8200"), ("Vault:Token", "root-token"), ("Vault:Mount", mount), ("Vault:Path", "booking-svc"));

        // Act
        await configuration.AddVaultAsync(vault).ConfigureAwait(false);

        // Assert
        Assert.That(vault.Requests.First().Uri, Is.EqualTo(new Uri("http://vault:8200/v1/secret/data/booking-svc")));
    }

    [TestCase("Vault:Token")]
    [TestCase("Vault:Path")]
    public void AddVaultAsync_WithAnAddressButAMissingSetting_ThrowsAndNamesTheSetting(string missing)
    {
        // Arrange
        using var vault = new FakeVault(_ => Answer(HttpStatusCode.OK, SecretJson));
        using ConfigurationManager configuration = VaultSettings();
        configuration[missing] = string.Empty;

        // Act
        InvalidOperationException? exception = Assert.ThrowsAsync<InvalidOperationException>(async () => await configuration.AddVaultAsync(vault).ConfigureAwait(false));

        // Assert
        Assert.That(exception?.Message, Does.Contain(missing));
        Assert.That(vault.Requests, Is.Empty);
    }

    // Vault:WaitSeconds is optional, and an unusable value means the default 60 s, never an early or endless wait
    [TestCase("")]
    [TestCase("not-a-number")]
    [TestCase("-5")]
    public void AddVaultAsync_WithNoUsableWaitSeconds_WaitsTheDefaultSixtySeconds(string waitSeconds)
    {
        // Arrange
        using var vault = new FakeVault(_ => Answer(HttpStatusCode.NotFound));
        using ConfigurationManager configuration = VaultSettings();
        configuration["Vault:WaitSeconds"] = waitSeconds;
        var time = new FakeTimeProvider();
        DateTimeOffset start = time.GetUtcNow();

        // Act
        InvalidOperationException? exception = Assert.ThrowsAsync<InvalidOperationException>(
            async () => await RunWithClockAsync(configuration.AddVaultAsync(vault, time), time, vault).ConfigureAwait(false));

        // Assert
        Assert.That(exception?.Message, Does.Contain("60 s"));
        Assert.That(
            time.GetUtcNow() - start,
            Is.GreaterThanOrEqualTo(TimeSpan.FromSeconds(60)).And.LessThanOrEqualTo(TimeSpan.FromSeconds(61)));
    }
}
