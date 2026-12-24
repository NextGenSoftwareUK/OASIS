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
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using NextGenSoftware.Utilities;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests;

/// <summary>
/// Legacy HyperDrive with a real MongoDB: a wallet's secrets stay on the account in the private store, with MongoDB alone
/// and with a local store registered beside it. Runs in CI and fails, rather than skips, without its fixture.
/// </summary>
[Collection(nameof(AccountFailoverKeepsSecretsTests))]
public sealed class LegacyMongoWalletTests
{
    private const ProviderType Chain = ProviderType.TRONOASIS;

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task WalletSecretsSavedThroughTheManagerAreKeptInMongoAndListed(bool withLocalStore, bool sync)
    {
        string uri = Environment.GetEnvironmentVariable("SUBSCRIPTION_TEST_MONGODB_URI") is { Length: > 0 } value
            ? value : throw new InvalidOperationException("SUBSCRIPTION_TEST_MONGODB_URI must name the owned test fixture.");
        string database = "hyperdrive_legacy_wallets_" + Guid.NewGuid().ToString("N");
        var folder = Directory.CreateTempSubdirectory("oasis-legacy-wallets-");
        var dna = Dna();
        dna.OASIS.StorageProviders.MongoDBOASIS = new() { ConnectionString = uri, DBName = database, NativeImportDBName = database };
        var mongo = new MongoDBOASIS(uri, database, dna);
        var local = new SQLLiteDBOASIS($"Data Source={Path.Combine(folder.FullName, "wallets.db")};Pooling=False");
        try
        {
            var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
            Assert.True(providers.RegisterProvider(mongo));
            if (withLocalStore)
            {
                Assert.True(providers.RegisterProvider(local));
                Assert.False((await local.ActivateProviderAsync()).IsError);
            }
            Assert.False((await providers.SetAndActivateCurrentStorageProviderAsync(mongo)).IsError);

            var id = Guid.NewGuid();
            var created = await mongo.SaveAvatarAsync(new Avatar
            {
                Id = id, Username = "legacy-" + id.ToString("N"), Email = id.ToString("N") + "@example.invalid",
                AvatarType = new EnumValue<AvatarType>(AvatarType.User), IsActive = true, CreatedDate = DateTime.UtcNow,
                Version = 1, VersionId = Guid.NewGuid()
            });
            Assert.False(created.IsError, created.Message);

            string key = "encrypted-key-" + id.ToString("N"), phrase = "encrypted-phrase-" + id.ToString("N");
            var wallets = new Dictionary<ProviderType, List<IProviderWallet>>
            {
                [Chain] = new() { new ProviderWallet
                {
                    Id = Guid.NewGuid(), WalletId = Guid.NewGuid(), AvatarId = id, ProviderType = Chain,
                    WalletAddress = "address", PublicKey = "public-key", PrivateKey = key, SecretRecoveryPhrase = phrase,
                    IsDefaultWallet = true
                } }
            };
            var manager = new WalletManager(mongo, dna, providers);
            var saved = sync ? manager.SaveProviderWalletsForAvatarById(id, wallets)
                : await manager.SaveProviderWalletsForAvatarByIdAsync(id, wallets);
            Assert.False(saved.IsError, saved.Message);

            var listed = sync ? manager.LoadProviderWalletsForAvatarById(id)
                : await manager.LoadProviderWalletsForAvatarByIdAsync(id);
            Assert.False(listed.IsError, listed.Message);
            Assert.Equal("address", Assert.Single(listed.Result.Values.SelectMany(x => x)).WalletAddress);

            // The store's own record, not the manager's answer: the secrets must be on it.
            var stored = await mongo.LoadAvatarAsync(id);
            Assert.False(stored.IsError, stored.Message);
            var wallet = Assert.Single(stored.Result.ProviderWallets[Chain]);
            Assert.Equal(key, wallet.PrivateKey);
            Assert.Equal(phrase, wallet.SecretRecoveryPhrase);
        }
        finally
        {
            await local.DeActivateProviderAsync();
            await mongo.DeActivateProviderAsync();
            await new MongoClient(uri).DropDatabaseAsync(database);
            folder.Delete(recursive: true);
        }
    }

    private static OASISDNA Dna() => new() { OASIS = new()
    {
        HyperDriveMode = HyperDriveModes.Legacy,
        Security = new() { SecretKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64)) },
        Logging = new() { LogToConsole = false, LogToFile = false }, ErrorHandling = new(), Email = new() { DisableAllEmails = true },
        SubscriptionConfig = new() { PlanType = "Gold" },
        StorageProviders = new() { LogSwitchingProviders = false, ProviderMethodCallTimeOutSeconds = 20 }
    } };
}
