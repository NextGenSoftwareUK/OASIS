using NextGenSoftware.OASIS.API.Core.Helpers;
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

// Runs alone: some cases put a store on the node-wide query-only list.
[CollectionDefinition(nameof(AccountFailoverKeepsSecretsTests), DisableParallelization = true)]
public sealed class AccountFailoverCollection { }

/// <summary>
/// The main store is a real provider pointed at a closed port, so an account save fails over to a real private database.
/// That database must end up with everything sign-in and wallets need. MongoDB and Neo4j run in CI and the tests fail,
/// rather than skip, when their fixtures are not there.
/// </summary>
[Collection(nameof(AccountFailoverKeepsSecretsTests))]
public sealed class AccountFailoverKeepsSecretsTests
{
    private const ProviderType Chain = ProviderType.TRONOASIS;
    private const string ClosedMongo = "mongodb://127.0.0.1:1/?serverSelectionTimeoutMS=1000&connectTimeoutMS=1000";

    [Theory]
    [InlineData(HyperDriveModes.V2)]
    [InlineData(HyperDriveModes.Legacy)]
    public async Task FailoverToSqliteKeepsSignInAndWallets(string mode)
    {
        var folder = Directory.CreateTempSubdirectory("oasis-account-failover-");
        var dna = Dna(mode, ProviderType.MongoDBOASIS, ProviderType.SQLLiteDBOASIS);
        var target = new SQLLiteDBOASIS($"Data Source={Path.Combine(folder.FullName, "accounts.db")};Pooling=False");
        try { await VerifyAsync(dna, new MongoDBOASIS(ClosedMongo, "unreachable", dna), target); }
        finally { (target as IDisposable)?.Dispose(); folder.Delete(recursive: true); }
    }

    [Theory]
    [InlineData(HyperDriveModes.V2)]
    [InlineData(HyperDriveModes.Legacy)]
    public async Task FailoverToMongoKeepsSignInAndWallets(string mode)
    {
        string uri = Required("SUBSCRIPTION_TEST_MONGODB_URI");
        string database = "hyperdrive_account_failover_" + Guid.NewGuid().ToString("N");
        var dna = Dna(mode, ProviderType.Neo4jOASIS, ProviderType.MongoDBOASIS);
        dna.OASIS.StorageProviders.MongoDBOASIS = new() { ConnectionString = uri, DBName = database, NativeImportDBName = database };
        var target = new MongoDBOASIS(uri, database, dna);
        try { await VerifyAsync(dna, new Neo4jOASIS("bolt://127.0.0.1:1", "neo4j", "unreachable"), target); }
        finally
        {
            await target.DeActivateProviderAsync();
            await new MongoClient(uri).DropDatabaseAsync(database);
        }
    }

    [Theory]
    [InlineData(HyperDriveModes.V2)]
    [InlineData(HyperDriveModes.Legacy)]
    public async Task FailoverToNeo4jKeepsSignInAndWallets(string mode)
    {
        var dna = Dna(mode, ProviderType.MongoDBOASIS, ProviderType.Neo4jOASIS);
        var target = new Neo4jOASIS(Required("OASIS_OWNED_NEO4J_URI"), "neo4j", Required("OASIS_OWNED_NEO4J_PASSWORD"));
        try { await VerifyAsync(dna, new MongoDBOASIS(ClosedMongo, "unreachable", dna), target); }
        finally { await target.DeActivateProviderAsync(); }
    }

    private static string Required(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
        ? value : throw new InvalidOperationException(name + " must name the owned test fixture.");

    private static OASISDNA Dna(string mode, params ProviderType[] order)
    {
        string all = string.Join(",", order);
        ProviderType main = order[0];
        return new OASISDNA { OASIS = new()
        {
            HyperDriveMode = mode,
            OASISHyperDriveConfig = new() { AutoFailoverEnabled = true, AutoReplicationEnabled = false, AutoLoadBalancingEnabled = false },
            Security = new()
            {
                SecretKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64)),
                AvatarPassword = new() { BCryptEncryptionEnabled = true }
            },
            Logging = new() { LogToConsole = false, LogToFile = false }, ErrorHandling = new(), Email = new() { DisableAllEmails = true },
            SubscriptionConfig = new() { PlanType = "Gold" },
            StorageProviders = new()
            {
                LogSwitchingProviders = false, AvatarLoginTimeoutSeconds = 30, ProviderMethodCallTimeOutSeconds = 20,
                AutoFailOverProviders = all, AutoFailOverProvidersForAvatarLogin = all,
                AutoLoadBalanceProviders = main.ToString(), AutoReplicationProviders = main.ToString()
            }
        } };
    }

    private static AvatarManager Route(OASISDNA dna, params IOASISStorageProvider[] stores)
    {
        var providers = new ProviderManager(null, dna);
        foreach (var store in stores) Assert.True(providers.RegisterProvider(store));
        var order = stores.Select(store => store.ProviderType.Value).ToArray();
        Assert.False(providers.PublishRoutingOverrides(new ProviderRoutingOverrides(true, false, false,
            order, order.Take(1), order.Take(1)), order[0]).IsError);
        Assert.False(providers.SetAndReplaceAutoFailOverListForProvidersForAvatarLogin(
            order.Select(type => new EnumValue<ProviderType>(type)).ToArray()).IsError);
        return new AvatarManager(stores[0], dna, providers);
    }

    private static async Task VerifyAsync(OASISDNA dna, IOASISStorageProvider unreachable, IOASISStorageProvider target)
    {
        Assert.False((await target.ActivateProviderAsync()).IsError);
        // The main store is down, not absent: it is taken as activated so that the save itself finds it unreachable.
        unreachable.IsProviderActivated = true;
        var avatars = Route(dna, unreachable, target);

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

        // Password reset while the main store is still down.
        var forgot = await avatars.ForgotPasswordAsync(id.ToString("N") + "@example.invalid");
        Assert.False(forgot.IsError, forgot.Message);
        // The request answers before the account work is done.
        await avatars.WaitForPendingPasswordResetsAsync();
        var pending = await target.LoadAvatarAsync(id);
        Assert.False(pending.IsError, pending.Message);
        string replacement = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        // Only the token's hash is stored, so the stored account is given the hash of a token the test knows.
        string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        pending.Result.ResetToken = PasswordResetTokenHash.Of(token);
        Assert.False((await target.SaveAvatarAsync(pending.Result)).IsError);
        var reset = await avatars.ResetPasswordAsync(token, null, replacement);
        if (dna.OASIS.HyperDriveMode == HyperDriveModes.Legacy)
        {
            // Legacy looks a reset token up in the current store only, so the reset is refused while that store is down.
            // The account keeps its password and wallet keys.
            Assert.True(reset.IsError);
            await AssertWalletAsync(target, id, key, phrase);
            var kept = await avatars.AuthenticateAsync("failover-" + id.ToString("N"), password, "127.0.0.1");
            Assert.False(kept.IsError, kept.Message);
            return;
        }
        Assert.False(reset.IsError, reset.Message);
        await AssertWalletAsync(target, id, key, phrase);
        var changed = await target.LoadAvatarAsync(id);
        Assert.True(BCrypt.Net.BCrypt.Verify(replacement, changed.Result.Password),
            "the reset was reported as done but the stored password is unchanged; reset token kept: " + (changed.Result.ResetToken != null));
        var again = await avatars.AuthenticateAsync("failover-" + id.ToString("N"), replacement, "127.0.0.1");
        Assert.False(again.IsError, again.Message);
    }

    // An existing account is updated while the main store cannot be read, and an outside store that answers reads
    // holds a copy without secrets. The private store after the main one keeps the password hash and wallet keys.
    [Theory]
    [InlineData(HyperDriveModes.V2, true)]
    [InlineData(HyperDriveModes.V2, false)]
    [InlineData(HyperDriveModes.Legacy, true)]
    [InlineData(HyperDriveModes.Legacy, false)]
    public async Task AnUpdateWithMongoDown_KeepsTheSecretsInNeo4j(string mode, bool sync)
    {
        var dna = Dna(mode, ProviderType.MongoDBOASIS, ProviderType.Neo4jOASIS, ProviderType.SQLLiteDBOASIS);
        var spare = new Neo4jOASIS(Required("OASIS_OWNED_NEO4J_URI"), "neo4j", Required("OASIS_OWNED_NEO4J_PASSWORD"));
        try { await VerifyUpdateAsync(dna, new MongoDBOASIS(ClosedMongo, "unreachable", dna), spare, sync); }
        finally { await spare.DeActivateProviderAsync(); }
    }

    [Theory]
    [InlineData(HyperDriveModes.V2, true)]
    [InlineData(HyperDriveModes.V2, false)]
    [InlineData(HyperDriveModes.Legacy, true)]
    [InlineData(HyperDriveModes.Legacy, false)]
    public async Task AnUpdateWithNeo4jDown_KeepsTheSecretsInMongo(string mode, bool sync)
    {
        string uri = Required("SUBSCRIPTION_TEST_MONGODB_URI");
        string database = "hyperdrive_account_update_" + Guid.NewGuid().ToString("N");
        var dna = Dna(mode, ProviderType.Neo4jOASIS, ProviderType.MongoDBOASIS, ProviderType.SQLLiteDBOASIS);
        dna.OASIS.StorageProviders.MongoDBOASIS = new() { ConnectionString = uri, DBName = database, NativeImportDBName = database };
        var spare = new MongoDBOASIS(uri, database, dna);
        try { await VerifyUpdateAsync(dna, new Neo4jOASIS("bolt://127.0.0.1:1", "neo4j", "unreachable"), spare, sync); }
        finally
        {
            await spare.DeActivateProviderAsync();
            await new MongoClient(uri).DropDatabaseAsync(database);
        }
    }

    // The same update with SQLite as the private spare, so it runs without a database server.
    [Theory]
    [InlineData(HyperDriveModes.V2, true)]
    [InlineData(HyperDriveModes.V2, false)]
    [InlineData(HyperDriveModes.Legacy, true)]
    [InlineData(HyperDriveModes.Legacy, false)]
    public async Task AnUpdateWithMongoDown_KeepsTheSecretsInSqlite(string mode, bool sync)
    {
        var folder = Directory.CreateTempSubdirectory("oasis-account-spare-");
        var dna = Dna(mode, ProviderType.MongoDBOASIS, ProviderType.SQLLiteDBOASIS, ProviderType.IPFSOASIS);
        var spare = new SQLLiteDBOASIS($"Data Source={Path.Combine(folder.FullName, "spare.db")};Pooling=False");
        try { await VerifyUpdateAsync(dna, new MongoDBOASIS(ClosedMongo, "unreachable", dna), spare, sync, ProviderType.IPFSOASIS); }
        finally { (spare as IDisposable)?.Dispose(); folder.Delete(recursive: true); }
    }

    // A second private store gets the same whole account when the first save is replicated.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ALegacyReplicaOfACallerUpdateKeepsTheSecrets(bool sync)
    {
        var folder = Directory.CreateTempSubdirectory("oasis-account-replica-");
        var dna = Dna(HyperDriveModes.Legacy, ProviderType.SQLLiteDBOASIS, ProviderType.LocalFileOASIS);
        dna.OASIS.StorageProviders.AutoReplicationProviders = ProviderType.LocalFileOASIS.ToString();
        var main = new SQLLiteDBOASIS($"Data Source={Path.Combine(folder.FullName, "main.db")};Pooling=False");
        var replica = new SQLLiteDBOASIS($"Data Source={Path.Combine(folder.FullName, "replica.db")};Pooling=False");
        replica.ProviderType = new EnumValue<ProviderType>(ProviderType.LocalFileOASIS);
        try
        {
            Assert.False((await main.ActivateProviderAsync()).IsError);
            Assert.False((await replica.ActivateProviderAsync()).IsError);
            var id = Guid.NewGuid();
            string hash = BCrypt.Net.BCrypt.HashPassword("made-up", 4);
            var account = Account(id, hash, "kept-key", "kept-phrase");
            Assert.False((await main.SaveAvatarAsync(account)).IsError);
            var avatars = Route(dna, main, replica);
            var update = await LoadAsCallerAsync(avatars, id);
            update.Title = "changed";

            var saved = sync
                ? avatars.SaveAvatar(update, autoReplicationMode: AutoReplicationMode.True)
                : await avatars.SaveAvatarAsync(update, autoReplicationMode: AutoReplicationMode.True);

            Assert.False(saved.IsError, saved.Message);
            await AssertWalletAsync(main, id, "kept-key", "kept-phrase");
            await AssertWalletAsync(replica, id, "kept-key", "kept-phrase");
            Assert.Equal(hash, (await replica.LoadAvatarAsync(id)).Result.Password);
        }
        finally
        {
            (main as IDisposable)?.Dispose();
            (replica as IDisposable)?.Dispose();
            folder.Delete(recursive: true);
        }
    }

    // An account asked for with its keys comes back with its wallets, whichever single-account or list load is used.
    [Theory]
    [InlineData(HyperDriveModes.V2)]
    [InlineData(HyperDriveModes.Legacy)]
    public async Task AnAccountLoadedWithKeysHasItsWallets(string mode)
    {
        var folder = Directory.CreateTempSubdirectory("oasis-account-keys-");
        var dna = Dna(mode, ProviderType.SQLLiteDBOASIS);
        var store = new SQLLiteDBOASIS($"Data Source={Path.Combine(folder.FullName, "keys.db")};Pooling=False");
        try
        {
            Assert.False((await store.ActivateProviderAsync()).IsError);
            var id = Guid.NewGuid();
            var seeded = await store.SaveAvatarAsync(Account(id, BCrypt.Net.BCrypt.HashPassword("made-up", 4), "kept-key", "kept-phrase"));
            Assert.False(seeded.IsError, seeded.Message);
            var avatars = Route(dna, store);

            var one = await avatars.LoadAvatarAsync(id, loadPrivateKeys: true);
            var all = await avatars.LoadAllAvatarsAsync(loadPrivateKeys: true);

            Assert.False(one.IsError, one.Message);
            Assert.Single(one.Result.ProviderWallets[Chain]);
            Assert.False(all.IsError, all.Message);
            Assert.Single(Assert.Single(all.Result, x => x.Id == id).ProviderWallets[Chain]);
        }
        finally { (store as IDisposable)?.Dispose(); folder.Delete(recursive: true); }
    }

    // A wallet the caller really takes off the list goes, also while the main store is down; the one kept is whole.
    [Fact]
    public async Task ARemovedWalletStaysRemovedOnTheSpare()
    {
        string uri = Required("SUBSCRIPTION_TEST_MONGODB_URI");
        string database = "hyperdrive_account_removal_" + Guid.NewGuid().ToString("N");
        var dna = Dna(HyperDriveModes.V2, ProviderType.Neo4jOASIS, ProviderType.MongoDBOASIS);
        dna.OASIS.StorageProviders.MongoDBOASIS = new() { ConnectionString = uri, DBName = database, NativeImportDBName = database };
        var spare = new MongoDBOASIS(uri, database, dna);
        try
        {
            Assert.False((await spare.ActivateProviderAsync()).IsError);
            var id = Guid.NewGuid();
            var account = Account(id, BCrypt.Net.BCrypt.HashPassword("made-up", 4), "kept-key", "kept-phrase");
            var removed = new ProviderWallet
            {
                WalletId = Guid.NewGuid(), AvatarId = id, ProviderType = Chain, WalletAddress = "removed-address",
                PublicKey = "removed-public-key", PrivateKey = "removed-key", SecretRecoveryPhrase = "removed-phrase"
            };
            account.ProviderWallets[Chain].Add(removed);
            var seeded = await spare.SaveAvatarAsync(account);
            Assert.False(seeded.IsError, seeded.Message);
            var main = new Neo4jOASIS("bolt://127.0.0.1:1", "neo4j", "unreachable") { IsProviderActivated = true };
            var avatars = Route(dna, main, spare);
            var update = await LoadAsCallerAsync(avatars, id, wallets: 2);
            Assert.Equal(1, update.ProviderWallets[Chain].RemoveAll(x => x.WalletId == removed.WalletId));

            var saved = await avatars.SaveAvatarAsync(update);

            Assert.False(saved.IsError, saved.Message);
            await AssertWalletAsync(spare, id, "kept-key", "kept-phrase");
        }
        finally
        {
            await spare.DeActivateProviderAsync();
            await new MongoClient(uri).DropDatabaseAsync(database);
        }
    }

    // What a signed-in caller holds: the wallets are there, without their private key or recovery phrase.
    private static async Task<IAvatar> LoadAsCallerAsync(AvatarManager avatars, Guid id, int wallets = 1)
    {
        var loaded = await avatars.LoadAvatarAsync(id);
        Assert.False(loaded.IsError, loaded.Message);
        Assert.Equal(wallets, loaded.Result.ProviderWallets[Chain].Count);
        Assert.All(loaded.Result.ProviderWallets[Chain], wallet =>
        {
            Assert.True(string.IsNullOrEmpty(wallet.PrivateKey));
            Assert.True(string.IsNullOrEmpty(wallet.SecretRecoveryPhrase));
        });
        return loaded.Result;
    }

    // Only the outside store answers: nothing is taken from it and the save is refused.
    [Theory]
    [InlineData(HyperDriveModes.V2, true)]
    [InlineData(HyperDriveModes.V2, false)]
    [InlineData(HyperDriveModes.Legacy, true)]
    [InlineData(HyperDriveModes.Legacy, false)]
    public async Task AnUpdateIsRefusedWhenOnlyAnOutsideStoreCanBeRead(string mode, bool sync)
    {
        var folder = Directory.CreateTempSubdirectory("oasis-account-outside-");
        var dna = Dna(mode, ProviderType.MongoDBOASIS, ProviderType.SQLLiteDBOASIS);
        var outside = new SQLLiteDBOASIS($"Data Source={Path.Combine(folder.FullName, "outside.db")};Pooling=False");
        try
        {
            var (id, copy) = await SeedOutsideAsync(outside);
            var main = new MongoDBOASIS(ClosedMongo, "unreachable", dna);
            main.IsProviderActivated = true;
            var avatars = Route(dna, main, outside);
            copy.Title = "changed";

            var saved = sync ? avatars.SaveAvatar(copy) : await avatars.SaveAvatarAsync(copy);

            Assert.True(saved.IsError);
            Assert.NotEqual("changed", (await outside.LoadAvatarAsync(id)).Result.Title);
        }
        finally
        {
            ProviderManager.DeclareQueryOnlyProviders(Array.Empty<ProviderType>());
            (outside as IDisposable)?.Dispose();
            folder.Delete(recursive: true);
        }
    }

    // No private store is up: a password or key change is refused, the outside store gets no copy of it, and the
    // private store still holds the original when it is back.
    [Theory]
    [InlineData(HyperDriveModes.V2, true)]
    [InlineData(HyperDriveModes.V2, false)]
    [InlineData(HyperDriveModes.Legacy, true)]
    [InlineData(HyperDriveModes.Legacy, false)]
    public async Task AChangeNoPrivateStoreTakesIsNotSaved(string mode, bool sync)
    {
        var folder = Directory.CreateTempSubdirectory("oasis-account-refused-");
        var dna = Dna(mode, ProviderType.MongoDBOASIS, ProviderType.IPFSOASIS);
        var home = new SQLLiteDBOASIS($"Data Source={Path.Combine(folder.FullName, "home.db")};Pooling=False");
        var outside = new SQLLiteDBOASIS($"Data Source={Path.Combine(folder.FullName, "outside.db")};Pooling=False");
        outside.ProviderType = new EnumValue<ProviderType>(ProviderType.IPFSOASIS);
        try
        {
            Assert.False((await home.ActivateProviderAsync()).IsError);
            Assert.False((await outside.ActivateProviderAsync()).IsError);
            ProviderManager.DeclareQueryOnlyProviders(new[] { ProviderType.IPFSOASIS });
            var id = Guid.NewGuid();
            string hash = BCrypt.Net.BCrypt.HashPassword(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)), 4);
            var seeded = await home.SaveAvatarAsync(Account(id, hash, "original-key", "original-phrase"));
            Assert.False(seeded.IsError, seeded.Message);
            var main = new MongoDBOASIS(ClosedMongo, "unreachable", dna);
            main.IsProviderActivated = true;
            var avatars = Route(dna, main, outside);
            var change = Account(id, BCrypt.Net.BCrypt.HashPassword("replacement", 4), "new-key", "new-phrase");

            var saved = sync ? avatars.SaveAvatar(change) : await avatars.SaveAvatarAsync(change);

            Assert.True(saved.IsError);
            Assert.Equal("AVATAR_PRIVATE_STORE_REQUIRED", saved.ErrorCode);
            Assert.Null((await outside.LoadAvatarAsync(id)).Result);
            await AssertWalletAsync(home, id, "original-key", "original-phrase");
            Assert.Equal(hash, (await home.LoadAvatarAsync(id)).Result.Password);
        }
        finally
        {
            ProviderManager.DeclareQueryOnlyProviders(Array.Empty<ProviderType>());
            (home as IDisposable)?.Dispose();
            (outside as IDisposable)?.Dispose();
            folder.Delete(recursive: true);
        }
    }

    private static async Task<(Guid, Avatar)> SeedOutsideAsync(IOASISStorageProvider outside, Guid? existing = null)
    {
        Assert.False((await outside.ActivateProviderAsync()).IsError);
        ProviderManager.DeclareQueryOnlyProviders(new[] { outside.ProviderType.Value });
        var id = existing ?? Guid.NewGuid();
        var copy = Account(id, null, null, null);
        var saved = await outside.SaveAvatarAsync(copy);
        Assert.False(saved.IsError, saved.Message);
        return (id, Account(id, null, null, null));
    }

    private static async Task VerifyUpdateAsync(OASISDNA dna, IOASISStorageProvider unreachable,
        IOASISStorageProvider spare, bool sync, ProviderType? outsideType = null)
    {
        var folder = Directory.CreateTempSubdirectory("oasis-account-outside-");
        var outside = new SQLLiteDBOASIS($"Data Source={Path.Combine(folder.FullName, "outside.db")};Pooling=False");
        if (outsideType != null) outside.ProviderType = new EnumValue<ProviderType>(outsideType.Value);
        try
        {
            Assert.False((await spare.ActivateProviderAsync()).IsError);
            var id = Guid.NewGuid();
            string hash = BCrypt.Net.BCrypt.HashPassword(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)), 4);
            string key = "encrypted-key-" + id.ToString("N"), phrase = "encrypted-phrase-" + id.ToString("N");
            var seeded = await spare.SaveAvatarAsync(Account(id, hash, key, phrase));
            Assert.False(seeded.IsError, seeded.Message);
            await SeedOutsideAsync(outside, id);
            unreachable.IsProviderActivated = true;
            var avatars = Route(dna, unreachable, spare, outside);
            var seededWallet = Assert.Single((await spare.LoadAvatarAsync(id)).Result.ProviderWallets[Chain]);
            var update = await LoadAsCallerAsync(avatars, id);
            update.Title = "changed";

            var saved = sync ? avatars.SaveAvatar(update) : await avatars.SaveAvatarAsync(update);

            Assert.False(saved.IsError, saved.Message);
            var stored = (await spare.LoadAvatarAsync(id)).Result;
            Assert.Equal("changed", stored.Title);
            Assert.Equal(hash, stored.Password);
            var wallet = Assert.Single(stored.ProviderWallets[Chain]);
            Assert.Equal(seededWallet.WalletId, wallet.WalletId);
            Assert.Equal(seededWallet.WalletAddress, wallet.WalletAddress);
            Assert.Equal(key, wallet.PrivateKey);
            Assert.Equal(phrase, wallet.SecretRecoveryPhrase);
        }
        finally
        {
            ProviderManager.DeclareQueryOnlyProviders(Array.Empty<ProviderType>());
            (outside as IDisposable)?.Dispose();
            folder.Delete(recursive: true);
        }
    }

    private static Avatar Account(Guid id, string? hash, string? key, string? phrase) => new()
    {
        Id = id, Username = "account-" + id.ToString("N"), Email = id.ToString("N") + "@example.invalid", Password = hash,
        AvatarType = new EnumValue<AvatarType>(AvatarType.User), Verified = DateTime.UtcNow, IsActive = true,
        CreatedDate = DateTime.UtcNow, Version = 1, VersionId = Guid.NewGuid(),
        ProviderWallets = key == null ? new() : new() { [Chain] = new() { new ProviderWallet
        {
            WalletId = Guid.NewGuid(), AvatarId = id, ProviderType = Chain, WalletAddress = "address", PublicKey = "public-key",
            PrivateKey = key, SecretRecoveryPhrase = phrase, IsDefaultWallet = true
        } } }
    };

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
