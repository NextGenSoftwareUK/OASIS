using System.Security.Cryptography;
using FluentAssertions;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using NextGenSoftware.Utilities;
using Xunit;
using RandomNumberGenerator = System.Security.Cryptography.RandomNumberGenerator;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests;

/// <summary>
/// Linking a wallet changes the account record once, at the version that was opened. MongoDB keeps the wallets in that
/// record and refuses a save of an out-of-date version, so these run against a real MongoDB (they fail, rather than skip,
/// without one). SQLite keeps a wallet list of its own as well, so there both the list and the record are written.
/// </summary>
public sealed class LinkedWalletSaveTests
{
    private const ProviderType Chain = ProviderType.EthereumOASIS;

    public enum Link { Address, PublicKey, PrivateKey, GeneratedKeyPair }

    public static TheoryData<Link, string> LinksAndModes
    {
        get
        {
            var data = new TheoryData<Link, string>();
            foreach (Link link in Enum.GetValues<Link>())
            {
                data.Add(link, HyperDriveModes.V2);
                data.Add(link, HyperDriveModes.Legacy);
            }
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(LinksAndModes))]
    public Task FirstAndSecondLinkSucceedAndKeepEveryKey(Link link, string mode) => WithMongoAsync(mode, async rig =>
    {
        var (id, seeded) = await rig.SeedAsync();
        var before = await rig.StoredAsync(id);

        for (int count = 1; count <= 2; count++)
        {
            var linked = rig.LinkTo(rig.Open(id), link);

            linked.IsError.Should().BeFalse(linked.Message);
            var stored = await rig.StoredAsync(id);
            if (mode == HyperDriveModes.V2)
                stored.Version.Should().Be(before.Version + count, "one link is one change to the record");
            var wallets = stored.ProviderWallets[Chain];
            wallets.Should().HaveCount(count + 1);
            ShouldKeep(wallets, seeded);
            var added = wallets.Single(x => x.WalletId == linked.Result.WalletId);
            if (link is Link.PrivateKey or Link.GeneratedKeyPair)
            {
                string.IsNullOrEmpty(added.PrivateKey).Should().BeFalse("the new wallet's encrypted key is stored");
                string.IsNullOrEmpty(added.SecretRecoveryPhrase).Should().BeFalse("the new wallet's encrypted phrase is stored");
            }
        }
    });

    // V2 only: a Legacy save never moves the account version on, so Legacy cannot tell that the record has changed
    // since it was opened.
    [Theory]
    [InlineData(Link.Address)]
    [InlineData(Link.PublicKey)]
    [InlineData(Link.PrivateKey)]
    [InlineData(Link.GeneratedKeyPair)]
    public Task AWalletAddedSinceTheAvatarWasOpenedRefusesTheLink(Link link) => WithMongoAsync(HyperDriveModes.V2, async rig =>
    {
        var (id, seeded) = await rig.SeedAsync();
        var opened = rig.Open(id);
        var other = rig.LinkTo(rig.Open(id), Link.GeneratedKeyPair);
        other.IsError.Should().BeFalse(other.Message);
        var between = await rig.StoredAsync(id);

        var linked = rig.LinkTo(opened, link);

        linked.IsError.Should().BeTrue("the record changed after it was opened");
        var stored = await rig.StoredAsync(id);
        stored.Version.Should().Be(between.Version);
        var wallets = stored.ProviderWallets[Chain];
        wallets.Select(x => x.WalletId).Should().BeEquivalentTo(new[] { seeded.WalletId, other.Result.WalletId });
        ShouldKeep(wallets, seeded);
        string.IsNullOrEmpty(wallets.Single(x => x.WalletId == other.Result.WalletId).PrivateKey).Should().BeFalse();
    });

    [Theory]
    [InlineData(Link.Address, HyperDriveModes.V2)]
    [InlineData(Link.PublicKey, HyperDriveModes.V2)]
    [InlineData(Link.PrivateKey, HyperDriveModes.V2)]
    [InlineData(Link.GeneratedKeyPair, HyperDriveModes.V2)]
    [InlineData(Link.GeneratedKeyPair, HyperDriveModes.Legacy)]
    public async Task AStoreWithItsOwnWalletListIsWrittenAsWellAsTheRecord(Link link, string mode)
    {
        var folder = Directory.CreateTempSubdirectory("oasis-linked-wallet-list-");
        var store = new SQLLiteDBOASIS($"Data Source={Path.Combine(folder.FullName, "wallets.db")};Pooling=False");
        try
        {
            var rig = await Rig.CreateAsync(Dna(mode, ProviderType.SQLLiteDBOASIS), store);
            var (id, _) = await rig.SeedAsync();

            var linked = rig.LinkTo(rig.Open(id), link);

            linked.IsError.Should().BeFalse(linked.Message);
            var list = await store.LoadProviderWalletsForAvatarByIdAsync(id);
            list.IsError.Should().BeFalse(list.Message);
            list.Result[Chain].Should().Contain(x => x.WalletId == linked.Result.WalletId, "the store's own list is written");
            (await rig.StoredAsync(id)).ProviderWallets[Chain].Should().Contain(x => x.WalletId == linked.Result.WalletId, "so is the record");
        }
        finally { (store as IDisposable)?.Dispose(); folder.Delete(recursive: true); }
    }

    // Compared as true or false, so that a failure never prints a key.
    private static void ShouldKeep(IEnumerable<IProviderWallet> wallets, IProviderWallet seeded)
    {
        var kept = wallets.Single(x => x.WalletId == seeded.WalletId);
        (kept.PrivateKey == seeded.PrivateKey).Should().BeTrue("the stored private key must be kept");
        (kept.SecretRecoveryPhrase == seeded.SecretRecoveryPhrase).Should().BeTrue("the stored recovery phrase must be kept");
        kept.WalletAddress.Should().Be(seeded.WalletAddress);
    }

    private static async Task WithMongoAsync(string mode, Func<Rig, Task> verify)
    {
        string uri = Environment.GetEnvironmentVariable("SUBSCRIPTION_TEST_MONGODB_URI") is { Length: > 0 } value
            ? value : throw new InvalidOperationException("SUBSCRIPTION_TEST_MONGODB_URI must name the owned test fixture.");
        string database = "linked_wallet_save_" + Guid.NewGuid().ToString("N");
        var dna = Dna(mode, ProviderType.MongoDBOASIS);
        dna.OASIS.StorageProviders.MongoDBOASIS = new() { ConnectionString = uri, DBName = database, NativeImportDBName = database };
        var store = new MongoDBOASIS(uri, database, dna);
        try { await verify(await Rig.CreateAsync(dna, store)); }
        finally
        {
            await store.DeActivateProviderAsync();
            await new MongoClient(uri).DropDatabaseAsync(database);
        }
    }

    private static OASISDNA Dna(string mode, ProviderType main) => new() { OASIS = new()
    {
        HyperDriveMode = mode,
        OASISHyperDriveConfig = new() { AutoFailoverEnabled = false, AutoReplicationEnabled = false, AutoLoadBalancingEnabled = false },
        Security = new()
        {
            SecretKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64)),
            OASISProviderPrivateKeys = new EncryptionSettings { Rijndael256EncryptionEnabled = true, Rijndael256Key = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)) }
        },
        Logging = new() { LogToConsole = false, LogToFile = false }, ErrorHandling = new(), Email = new() { DisableAllEmails = true },
        SubscriptionConfig = new() { PlanType = "Gold" },
        StorageProviders = new()
        {
            LogSwitchingProviders = false, ProviderMethodCallTimeOutSeconds = 20,
            AutoFailOverProviders = main.ToString(), AutoFailOverProvidersForAvatarLogin = main.ToString(),
            AutoLoadBalanceProviders = main.ToString(), AutoReplicationProviders = main.ToString()
        }
    } };

    private sealed record Rig(IOASISStorageProvider Store, AvatarManager Avatars, KeyManager Keys)
    {
        public static async Task<Rig> CreateAsync(OASISDNA dna, IOASISStorageProvider store)
        {
            var activated = await store.ActivateProviderAsync();
            activated.IsError.Should().BeFalse(activated.Message);
            var runtime = new ProviderManager(null, dna);
            runtime.RegisterProvider(store).Should().BeTrue();
            var only = new[] { store.ProviderType.Value };
            runtime.PublishRoutingOverrides(new ProviderRoutingOverrides(true, false, false, only, only, only), only[0]).IsError.Should().BeFalse();
            runtime.SetAndActivateCurrentStorageProvider(store).IsError.Should().BeFalse();
            var avatars = new AvatarManager(store, dna, runtime);
            return new Rig(store, avatars, new KeyManager(store, dna, runtime, avatars, new WalletManager(store, dna, runtime, avatars)));
        }

        /// <summary>An account with one wallet that has a key, so every link has a key it must not lose.</summary>
        public async Task<(Guid Id, IProviderWallet Wallet)> SeedAsync()
        {
            var id = Guid.NewGuid();
            var wallet = new ProviderWallet
            {
                WalletId = Guid.NewGuid(), AvatarId = id, ProviderType = Chain, WalletAddress = "seeded-" + id.ToString("N"),
                PublicKey = "seeded-key-" + id.ToString("N"), PrivateKey = "encrypted-key-" + id.ToString("N"),
                SecretRecoveryPhrase = "encrypted-phrase-" + id.ToString("N"), IsDefaultWallet = true
            };
            var saved = await Store.SaveAvatarAsync(new Avatar
            {
                Id = id, Username = "linker-" + id.ToString("N"), Email = id.ToString("N") + "@example.invalid",
                AvatarType = new EnumValue<AvatarType>(AvatarType.User), Verified = DateTime.UtcNow, IsActive = true,
                CreatedDate = DateTime.UtcNow, Version = 1, VersionId = Guid.NewGuid(),
                ProviderWallets = new() { [Chain] = new() { wallet } }
            });
            saved.IsError.Should().BeFalse(saved.Message);
            // A store with its own wallet list holds the wallets there as well as in the record.
            if (Store is SQLLiteDBOASIS list)
            {
                var listed = await list.SaveProviderWalletsForAvatarByIdAsync(id, new() { [Chain] = new() { wallet } });
                listed.IsError.Should().BeFalse(listed.Message);
            }
            return (id, (await StoredAsync(id)).ProviderWallets[Chain].Single());
        }

        /// <summary>The account as the link endpoints load it: the synchronous load, wallets and their keys included.</summary>
        public IAvatar Open(Guid id)
        {
            var opened = Avatars.LoadAvatar(id, true, false);
            opened.IsError.Should().BeFalse(opened.Message);
            opened.Result.ProviderWallets[Chain].Should().Contain(x => x.WalletAddress == "seeded-" + id.ToString("N"), "a link must start from every wallet the account has");
            return opened.Result;
        }

        public async Task<IAvatar> StoredAsync(Guid id)
        {
            var stored = await Store.LoadAvatarAsync(id);
            stored.IsError.Should().BeFalse(stored.Message);
            return stored.Result;
        }

        public OASISResult<IProviderWallet> LinkTo(IAvatar avatar, Link link)
        {
            IKeyPairAndWallet pair = KeyHelper.GenerateKeyValuePairAndWalletAddress();
            return link switch
            {
                Link.Address => Keys.LinkProviderWalletAddressToAvatar(Guid.Empty, avatar, Chain, pair.WalletAddressLegacy),
                Link.PublicKey => Keys.LinkProviderPublicKeyToAvatar(Guid.Empty, avatar, Chain, pair.PublicKey, pair.WalletAddressLegacy),
                Link.PrivateKey => Keys.LinkProviderPrivateKeyToAvatar(Guid.Empty, avatar, Chain, pair.PrivateKey),
                _ => Keys.GenerateKeyPairWithWalletAddressAndLinkProviderKeysToAvatar(avatar, Chain)
            };
        }
    }
}
