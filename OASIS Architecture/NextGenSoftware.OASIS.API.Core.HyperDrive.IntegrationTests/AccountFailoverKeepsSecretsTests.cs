using System.Security.Cryptography;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
using NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using NextGenSoftware.Utilities;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests;

/// <summary>
/// The main store is a real provider pointed at a closed port, so an account save fails over to a real private database.
/// That database must end up with everything sign-in and wallets need. MongoDB and Neo4j run in CI and the tests fail,
/// rather than skip, when their fixtures are not there.
/// </summary>
public sealed class AccountFailoverKeepsSecretsTests
{
    private const ProviderType Chain = ProviderType.TRONOASIS;
    private const string ClosedMongo = "mongodb://127.0.0.1:1/?serverSelectionTimeoutMS=1000&connectTimeoutMS=1000";

    [Fact]
    public async Task FailoverToSqliteKeepsSignInAndWallets()
    {
        var folder = Directory.CreateTempSubdirectory("oasis-account-failover-");
        var dna = Dna(ProviderType.MongoDBOASIS, ProviderType.SQLLiteDBOASIS);
        var target = new SQLLiteDBOASIS($"Data Source={Path.Combine(folder.FullName, "accounts.db")};Pooling=False");
        try { await VerifyAsync(dna, new MongoDBOASIS(ClosedMongo, "unreachable", dna), target); }
        finally { (target as IDisposable)?.Dispose(); folder.Delete(recursive: true); }
    }

    [Fact]
    public async Task FailoverToMongoKeepsSignInAndWallets()
    {
        string uri = Required("SUBSCRIPTION_TEST_MONGODB_URI");
        string database = "hyperdrive_account_failover_" + Guid.NewGuid().ToString("N");
        var dna = Dna(ProviderType.Neo4jOASIS, ProviderType.MongoDBOASIS);
        dna.OASIS.StorageProviders.MongoDBOASIS = new() { ConnectionString = uri, DBName = database, NativeImportDBName = database };
        var target = new MongoDBOASIS(uri, database, dna);
        try { await VerifyAsync(dna, new Neo4jOASIS("bolt://127.0.0.1:1", "neo4j", "unreachable"), target); }
        finally
        {
            await target.DeActivateProviderAsync();
            await new MongoClient(uri).DropDatabaseAsync(database);
        }
    }

    [Fact]
    public async Task FailoverToNeo4jKeepsSignInAndWallets()
    {
        var dna = Dna(ProviderType.MongoDBOASIS, ProviderType.Neo4jOASIS);
        var target = new Neo4jOASIS(Required("OASIS_OWNED_NEO4J_URI"), "neo4j", Required("OASIS_OWNED_NEO4J_PASSWORD"));
        try { await VerifyAsync(dna, new MongoDBOASIS(ClosedMongo, "unreachable", dna), target); }
        finally { await target.DeActivateProviderAsync(); }
    }

    private static string Required(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
        ? value : throw new InvalidOperationException(name + " must name the owned test fixture.");

    private static OASISDNA Dna(ProviderType main, ProviderType fallback)
    {
        string both = main + "," + fallback;
        return new OASISDNA { OASIS = new()
        {
            HyperDriveMode = HyperDriveModes.V2,
            OASISHyperDriveConfig = new() { AutoFailoverEnabled = true, AutoReplicationEnabled = false, AutoLoadBalancingEnabled = false },
            Security = new() { SecretKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64)) },
            Logging = new() { LogToConsole = false, LogToFile = false }, ErrorHandling = new(), Email = new() { DisableAllEmails = true },
            SubscriptionConfig = new() { PlanType = "Gold" },
            StorageProviders = new()
            {
                LogSwitchingProviders = false, AvatarLoginTimeoutSeconds = 30, ProviderMethodCallTimeOutSeconds = 20,
                AutoFailOverProviders = both, AutoFailOverProvidersForAvatarLogin = both,
                AutoLoadBalanceProviders = main.ToString(), AutoReplicationProviders = main.ToString()
            }
        } };
    }

    private static async Task VerifyAsync(OASISDNA dna, IOASISStorageProvider unreachable, IOASISStorageProvider target)
    {
        Assert.False((await target.ActivateProviderAsync()).IsError);
        var providers = new ProviderManager(null, dna);
        Assert.True(providers.RegisterProvider(unreachable));
        Assert.True(providers.RegisterProvider(target));
        var order = new[] { unreachable.ProviderType.Value, target.ProviderType.Value };
        Assert.False(providers.PublishRoutingOverrides(new ProviderRoutingOverrides(true, false, false,
            order, order.Take(1), order.Take(1)), order[0]).IsError);
        Assert.False(providers.SetAndReplaceAutoFailOverListForProvidersForAvatarLogin(
            order.Select(type => new EnumValue<ProviderType>(type)).ToArray()).IsError);
        // The main store is down, not absent: it is taken as activated so that the save itself finds it unreachable.
        unreachable.IsProviderActivated = true;
        var avatars = new AvatarManager(unreachable, dna, providers);

        var id = Guid.NewGuid();
        string password = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        string key = "encrypted-key-" + id.ToString("N"), phrase = "encrypted-phrase-" + id.ToString("N");
        var saved = await avatars.SaveAvatarAsync(new Avatar
        {
            Id = id, Username = "failover-" + id.ToString("N"), Email = id.ToString("N") + "@example.invalid",
            Password = BCrypt.Net.BCrypt.HashPassword(password, 4), AvatarType = new EnumValue<AvatarType>(AvatarType.User),
            Verified = DateTime.UtcNow, IsActive = true, CreatedDate = DateTime.UtcNow, Version = 1, VersionId = Guid.NewGuid(),
            ProviderWallets = new() { [Chain] = new() { new ProviderWallet
            {
                WalletId = Guid.NewGuid(), AvatarId = id, ProviderType = Chain, WalletAddress = "address", PublicKey = "public-key",
                PrivateKey = key, SecretRecoveryPhrase = phrase, IsDefaultWallet = true
            } } }
        }, hideAuthDetails: false);
        Assert.False(saved.IsError, saved.Message);
        await AssertWalletAsync(target, id, key, phrase);

        var signedIn = await avatars.AuthenticateAsync("failover-" + id.ToString("N"), password, "127.0.0.1");

        Assert.False(signedIn.IsError, signedIn.Message);
        Assert.False(string.IsNullOrWhiteSpace(signedIn.Result.JwtToken));
        await AssertWalletAsync(target, id, key, phrase);
    }

    private static async Task AssertWalletAsync(IOASISStorageProvider store, Guid id, string key, string phrase)
    {
        var stored = await store.LoadAvatarAsync(id);
        Assert.False(stored.IsError, stored.Message);
        Assert.False(string.IsNullOrEmpty(stored.Result.Password));
        var wallet = Assert.Single(stored.Result.ProviderWallets[Chain]);
        Assert.Equal(key, wallet.PrivateKey);
        Assert.Equal(phrase, wallet.SecretRecoveryPhrase);
    }
}
