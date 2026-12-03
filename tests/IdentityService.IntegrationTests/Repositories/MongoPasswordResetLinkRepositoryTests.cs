using IdentityService.Application;
using IdentityService.Domain;
using IdentityService.Repositories;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Driver;

namespace IdentityService.IntegrationTests.Repositories;

/// <summary>
/// Nulstillingslinks stored in MongoDB (#1097). Like <see cref="MongoAccountRepositoryTests"/>, each test logs in as identity-svc
/// with readWrite on its own database.
/// </summary>
public sealed class MongoPasswordResetLinkRepositoryTests
{
    private const string Username = "identity-svc";
    private const string Token = "a-long-random-token";

    /// <summary>Whole milliseconds, because MongoDB stores dates to the millisecond.</summary>
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 20, 0, 0, TimeSpan.Zero);

    private ServiceProvider? _provider;

    private async Task<IPasswordResetLinkRepository> RepositoryAsync()
    {
        string database = $"identity-{Guid.NewGuid():N}";
        string password = $"made-up-{Guid.NewGuid():N}";
        using (var root = new MongoClient(MongoDbContainerSetUp.RootConnectionString))
        {
            var createUser = new BsonDocument
            {
                { "createUser", Username },
                { "pwd", password },
                { "roles", new BsonArray { new BsonDocument { { "role", "readWrite" }, { "db", database } } } },
            };
            await root.GetDatabase(database).RunCommandAsync<BsonDocument>(createUser).ConfigureAwait(false);
        }

        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["MongoDb:Host"] = MongoDbContainerSetUp.Host,
                ["MongoDb:Port"] = MongoDbContainerSetUp.Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["MongoDb:Database"] = database,
                ["MongoDb:Username"] = Username,
                ["MongoDb:Password"] = password,
            })
            .Build();
        _provider = new ServiceCollection().AddSingleton(configuration).AddMongoPasswordResetLinkRepository().BuildServiceProvider();
        return _provider.GetRequiredService<IPasswordResetLinkRepository>();
    }

    [TearDown]
    public async Task DisposeProviderAsync()
    {
        if (_provider is not null)
        {
            await _provider.DisposeAsync().ConfigureAwait(false);
        }
    }

    [Test]
    public async Task FindByTokenHashAsync_AfterAddAsync_ReturnsTheSameUnusedLink()
    {
        // Arrange
        IPasswordResetLinkRepository repository = await RepositoryAsync().ConfigureAwait(false);
        var link = PasswordResetLink.Create(Guid.NewGuid(), Token, Now);
        await repository.AddAsync(link, CancellationToken.None).ConfigureAwait(false);

        // Act
        PasswordResetLink? found = await repository.FindByTokenHashAsync(PasswordResetLink.HashToken(Token), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(found?.Id, Is.EqualTo(link.Id));
        Assert.That(found?.AccountId, Is.EqualTo(link.AccountId));
        Assert.That(found?.TokenHash, Is.EqualTo(link.TokenHash));
        Assert.That(found?.ExpiresAt, Is.EqualTo(Now + PasswordResetLink.Lifetime));
        Assert.That(found?.UsedAt, Is.Null);
    }

    [Test]
    public async Task FindByTokenHashAsync_WithAnUnknownHash_ReturnsNull()
    {
        // Arrange
        IPasswordResetLinkRepository repository = await RepositoryAsync().ConfigureAwait(false);
        await repository.AddAsync(PasswordResetLink.Create(Guid.NewGuid(), Token, Now), CancellationToken.None).ConfigureAwait(false);

        // Act
        PasswordResetLink? found = await repository.FindByTokenHashAsync(PasswordResetLink.HashToken("another-token"), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(found, Is.Null);
    }

    [Test]
    public async Task SaveUsedAsync_WithAnUnusedLink_StoresWhenItWasUsed()
    {
        // Arrange
        IPasswordResetLinkRepository repository = await RepositoryAsync().ConfigureAwait(false);
        var link = PasswordResetLink.Create(Guid.NewGuid(), Token, Now);
        await repository.AddAsync(link, CancellationToken.None).ConfigureAwait(false);
        link.Use(Now.AddMinutes(5));

        // Act
        bool saved = await repository.SaveUsedAsync(link, CancellationToken.None).ConfigureAwait(false);

        // Assert
        PasswordResetLink? found = await repository.FindByTokenHashAsync(link.TokenHash, CancellationToken.None).ConfigureAwait(false);
        Assert.That(saved, Is.True);
        Assert.That(found?.UsedAt, Is.EqualTo(Now.AddMinutes(5)));
    }

    [Test]
    public async Task SaveUsedAsync_WhenTheStoredLinkWasUsedBefore_AnswersFalseAndKeepsTheFirstUse()
    {
        // Arrange: two requests read the same unused link, then both use it.
        IPasswordResetLinkRepository repository = await RepositoryAsync().ConfigureAwait(false);
        await repository.AddAsync(PasswordResetLink.Create(Guid.NewGuid(), Token, Now), CancellationToken.None).ConfigureAwait(false);
        PasswordResetLink? first = await repository.FindByTokenHashAsync(PasswordResetLink.HashToken(Token), CancellationToken.None).ConfigureAwait(false);
        PasswordResetLink? second = await repository.FindByTokenHashAsync(PasswordResetLink.HashToken(Token), CancellationToken.None).ConfigureAwait(false);
        Assume.That(first, Is.Not.Null);
        Assume.That(second, Is.Not.Null);
        first?.Use(Now.AddMinutes(5));
        second?.Use(Now.AddMinutes(6));
        await repository.SaveUsedAsync(first ?? throw new AssertionException("first"), CancellationToken.None).ConfigureAwait(false);

        // Act
        bool saved = await repository.SaveUsedAsync(second ?? throw new AssertionException("second"), CancellationToken.None).ConfigureAwait(false);

        // Assert
        PasswordResetLink? found = await repository.FindByTokenHashAsync(PasswordResetLink.HashToken(Token), CancellationToken.None).ConfigureAwait(false);
        Assert.That(saved, Is.False);
        Assert.That(found?.UsedAt, Is.EqualTo(Now.AddMinutes(5)));
    }

    [Test]
    public async Task SaveUsedAsync_WithALinkThatIsNotStored_AnswersFalse()
    {
        // Arrange
        IPasswordResetLinkRepository repository = await RepositoryAsync().ConfigureAwait(false);
        var link = PasswordResetLink.Create(Guid.NewGuid(), Token, Now);
        link.Use(Now.AddMinutes(5));

        // Act
        bool saved = await repository.SaveUsedAsync(link, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(saved, Is.False);
    }

    [Test]
    public async Task AddAsync_WithATokenHashThatIsStoredAlready_IsRejected()
    {
        // Arrange
        IPasswordResetLinkRepository repository = await RepositoryAsync().ConfigureAwait(false);
        await repository.AddAsync(PasswordResetLink.Create(Guid.NewGuid(), Token, Now), CancellationToken.None).ConfigureAwait(false);

        // Act
        Task add = repository.AddAsync(PasswordResetLink.Create(Guid.NewGuid(), Token, Now), CancellationToken.None);

        // Assert
        MongoWriteException? exception = Assert.ThrowsAsync<MongoWriteException>(async () => await add.ConfigureAwait(false));
        Assert.That(exception?.WriteError.Category, Is.EqualTo(ServerErrorCategory.DuplicateKey));
    }
}
