using IdentityService.Application;
using IdentityService.Domain;
using IdentityService.Repositories;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Driver;

namespace IdentityService.IntegrationTests.Repositories;

/// <summary>
/// Accounts stored in MongoDB (#233). Like compose (deploy/compose/mongodb/init), each test first creates the service's user
/// with readWrite on its own database, so the repository logs in as identity-svc does.
/// </summary>
public sealed class MongoAccountRepositoryTests
{
    private const string Username = "identity-svc";
    private const string PasswordHash = "AQAAAAIAAYagAAAAEhash";

    private ServiceProvider? _provider;
    private string _database = string.Empty;

    private async Task<IAccountRepository> RepositoryAsync()
    {
        string database = $"identity-{Guid.NewGuid():N}";
        _database = database;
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
        _provider = new ServiceCollection().AddSingleton(configuration).AddMongoAccountRepository().BuildServiceProvider();
        return _provider.GetRequiredService<IAccountRepository>();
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
    public async Task FindByEmailAsync_AfterAddAsync_ReturnsTheSameAccount()
    {
        // Arrange
        IAccountRepository repository = await RepositoryAsync().ConfigureAwait(false);
        var account = Account.Create("anna@fitlife.example", PasswordHash);
        await repository.AddAsync(account, CancellationToken.None).ConfigureAwait(false);

        // Act
        Account? found = await repository.FindByEmailAsync("anna@fitlife.example", CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(found?.Id, Is.EqualTo(account.Id));
        Assert.That(found?.Email, Is.EqualTo(account.Email));
        Assert.That(found?.PasswordHash, Is.EqualTo(PasswordHash));
        Assert.That(found?.Roles, Is.EqualTo(new[] { Role.Medlem }));
    }

    [Test]
    public async Task ListAsync_ReturnsEveryStoredAccountWithItsRoles()
    {
        // Arrange
        IAccountRepository repository = await RepositoryAsync().ConfigureAwait(false);
        var anna = Account.Create("anna@fitlife.example", PasswordHash);
        var admin = Account.Create("admin@fitlife.example", PasswordHash, Role.Admin);
        await repository.AddAsync(anna, CancellationToken.None).ConfigureAwait(false);
        await repository.AddAsync(admin, CancellationToken.None).ConfigureAwait(false);

        // Act
        IReadOnlyList<Account> accounts = await repository.ListAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(accounts.Select(account => account.Id), Is.EquivalentTo(new[] { anna.Id, admin.Id }));
        Assert.That(accounts.Single(account => account.Id == admin.Id).Roles, Is.EqualTo(new[] { Role.Admin, Role.Medlem }));
        Assert.That(accounts.Single(account => account.Id == anna.Id).Roles, Is.EqualTo(new[] { Role.Medlem }));
    }

    [Test]
    public async Task ListAsync_WithNoAccounts_ReturnsAnEmptyList()
    {
        // Arrange
        IAccountRepository repository = await RepositoryAsync().ConfigureAwait(false);

        // Act
        IReadOnlyList<Account> accounts = await repository.ListAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(accounts, Is.Empty);
    }

    [Test]
    public async Task AddAsync_WithANewEmail_AnswersThatTheEmailWasFree()
    {
        // Arrange
        IAccountRepository repository = await RepositoryAsync().ConfigureAwait(false);

        // Act
        bool added = await repository.AddAsync(Account.Create("anna@fitlife.example", PasswordHash), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(added, Is.True);
    }

    [Test]
    public async Task FindByEmailAsync_WithAnUnknownEmail_ReturnsNull()
    {
        // Arrange
        IAccountRepository repository = await RepositoryAsync().ConfigureAwait(false);
        await repository.AddAsync(Account.Create("anna@fitlife.example", PasswordHash), CancellationToken.None).ConfigureAwait(false);

        // Act
        Account? found = await repository.FindByEmailAsync("bo@fitlife.example", CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(found, Is.Null);
    }

    [Test]
    public async Task AddAsync_WithTheSameEmailInAnotherLetterCase_IsRejected()
    {
        // Arrange
        IAccountRepository repository = await RepositoryAsync().ConfigureAwait(false);
        await repository.AddAsync(Account.Create("anna@fitlife.example", PasswordHash), CancellationToken.None).ConfigureAwait(false);

        // Act
        bool added = await repository.AddAsync(Account.Create("Anna@FitLife.Example", PasswordHash), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(added, Is.False);
    }

    [Test]
    public async Task FindByEmailAsync_WithAnotherLetterCase_ReturnsTheAccount()
    {
        // Arrange
        IAccountRepository repository = await RepositoryAsync().ConfigureAwait(false);
        var account = Account.Create("anna@fitlife.example", PasswordHash);
        await repository.AddAsync(account, CancellationToken.None).ConfigureAwait(false);

        // Act
        Account? found = await repository.FindByEmailAsync("ANNA@fitlife.example", CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(found?.Id, Is.EqualTo(account.Id));
    }

    [Test]
    public async Task SaveRolesAsync_AfterGiveRole_StoresTheNewRoles()
    {
        // Arrange
        IAccountRepository repository = await RepositoryAsync().ConfigureAwait(false);
        var account = Account.Create("anna@fitlife.example", PasswordHash);
        await repository.AddAsync(account, CancellationToken.None).ConfigureAwait(false);
        account.GiveRole(Role.Traener);

        // Act
        bool saved = await repository.SaveRolesAsync(account, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Account? found = await repository.FindByIdAsync(account.Id, CancellationToken.None).ConfigureAwait(false);
        Assert.That((saved, found?.Roles), Is.EqualTo((true, new[] { Role.Medlem, Role.Traener })));
    }

    [Test]
    public async Task SaveRolesAsync_ForAnUnknownAccount_ReturnsFalse()
    {
        // Arrange
        IAccountRepository repository = await RepositoryAsync().ConfigureAwait(false);

        // Act
        bool saved = await repository.SaveRolesAsync(Account.Create("bo@fitlife.example", PasswordHash), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(saved, Is.False);
    }

    [Test]
    public async Task SavePasswordHashAsync_StoresTheNewHashAndKeepsTheRest()
    {
        // Arrange (#1195)
        IAccountRepository repository = await RepositoryAsync().ConfigureAwait(false);
        var account = Account.Create("anna@fitlife.example", PasswordHash, Role.Traener);
        await repository.AddAsync(account, CancellationToken.None).ConfigureAwait(false);
        account.SetPasswordHash("AQAAAAIAAYagAAAAEnew");

        // Act
        bool saved = await repository.SavePasswordHashAsync(account, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Account? found = await repository.FindByIdAsync(account.Id, CancellationToken.None).ConfigureAwait(false);
        Assert.That((saved, found?.PasswordHash, found?.Email), Is.EqualTo((true, "AQAAAAIAAYagAAAAEnew", "anna@fitlife.example")));
        Assert.That(found?.Roles, Is.EqualTo(new[] { Role.Traener, Role.Medlem }));
    }

    [Test]
    public async Task SavePasswordHashAsync_ForAnUnknownAccount_ReturnsFalse()
    {
        // Arrange
        IAccountRepository repository = await RepositoryAsync().ConfigureAwait(false);

        // Act
        bool saved = await repository.SavePasswordHashAsync(Account.Create("bo@fitlife.example", PasswordHash), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(saved, Is.False);
    }

    [Test]
    public async Task FindByIdAsync_ForAStaffAccountStoredWithoutMedlem_HoldsMedlem()
    {
        // Arrange: an account stored before #1140, with Træner alone
        IAccountRepository repository = await RepositoryAsync().ConfigureAwait(false);
        var account = Account.Create("bo@fitlife.example", PasswordHash);
        await repository.AddAsync(account, CancellationToken.None).ConfigureAwait(false);
        using (var root = new MongoClient(MongoDbContainerSetUp.RootConnectionString))
        {
            await root.GetDatabase(_database).GetCollection<BsonDocument>("accounts").UpdateOneAsync(
                new BsonDocument("Email", "bo@fitlife.example"),
                new BsonDocument("$set", new BsonDocument("Roles", new BsonArray { "Træner" }))).ConfigureAwait(false);
        }

        // Act
        Account? found = await repository.FindByIdAsync(account.Id, CancellationToken.None).ConfigureAwait(false);

        // Assert: staff are always members, from the next log-in
        Assert.That(found?.Roles, Is.EquivalentTo(new[] { Role.Traener, Role.Medlem }));
    }
}
