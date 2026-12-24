using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.LocalFileOASIS;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using NextGenSoftware.Utilities;
using WalletMap = System.Collections.Generic.Dictionary<NextGenSoftware.OASIS.API.Core.Enums.ProviderType, System.Collections.Generic.List<NextGenSoftware.OASIS.API.Core.Interfaces.IProviderWallet>>;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests;

/// <summary>
/// The Legacy HyperDrive mode gives wallet keys only to local stores, so on a node that later runs in V2 the primary store can
/// hold a wallet without its key while a replica holds the key. Saving the avatar in V2 must not blank the replica's key. The
/// primary is a real local file store and the replica a real SQLite database, both new for each test.
/// </summary>
public sealed class AvatarReplicaKeepsWalletKeysTests
{
    private const ProviderType Chain = ProviderType.TRONOASIS;
    private const string Key = "encrypted-private-key";
    private const string Phrase = "encrypted-recovery-phrase";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task SavingAnAvatarKeepsAKeyOnlyTheReplicaHolds(bool sync) => WithStoresAsync(async rig =>
    {
        (Guid id, Guid walletId) = await rig.SeedAsync();
        IAvatar avatar = (await rig.Primary.LoadAvatarAsync(id)).Result;
        avatar.FirstName = "Renamed";

        var saved = sync ? rig.Avatars.SaveAvatar(avatar) : await rig.Avatars.SaveAvatarAsync(avatar);

        saved.IsError.Should().BeFalse(saved.Message);
        IAvatar replica = (await rig.Replica.LoadAvatarAsync(id)).Result;
        replica.FirstName.Should().Be("Renamed", "the save has to reach the replica for this test to mean anything");
        IProviderWallet wallet = replica.ProviderWallets[Chain].Should().ContainSingle().Subject;
        wallet.WalletId.Should().Be(walletId);
        wallet.PrivateKey.Should().Be(Key);
        wallet.SecretRecoveryPhrase.Should().Be(Phrase);
        avatar.ProviderWallets[Chain].Single().PrivateKey.Should().BeNullOrEmpty("the caller's own avatar is not changed");
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task AWalletRemovedFromTheAvatarIsNotBroughtBackByTheReplica(bool sync) => WithStoresAsync(async rig =>
    {
        (Guid id, _) = await rig.SeedAsync();
        IAvatar avatar = (await rig.Primary.LoadAvatarAsync(id)).Result;
        avatar.FirstName = "Renamed";
        avatar.ProviderWallets[Chain].Clear();

        var saved = sync ? rig.Avatars.SaveAvatar(avatar) : await rig.Avatars.SaveAvatarAsync(avatar);

        saved.IsError.Should().BeFalse(saved.Message);
        IAvatar replica = (await rig.Replica.LoadAvatarAsync(id)).Result;
        replica.FirstName.Should().Be("Renamed");
        replica.ProviderWallets.Values.SelectMany(wallets => wallets).Should().BeEmpty();
    });

    private static async Task WithStoresAsync(Func<Rig, Task> verify)
    {
        var folder = Directory.CreateTempSubdirectory("oasis-replica-keys-");
        try
        {
            var primary = new LocalFileOASIS(filePath: folder.FullName + Path.DirectorySeparatorChar, storageDirectory: folder.FullName);
            using var replica = new SQLLiteDBOASIS($"Data Source={Path.Combine(folder.FullName, "replica.db")};Pooling=False");
            foreach (IOASISStorageProvider store in new IOASISStorageProvider[] { primary, replica })
            {
                var activated = await store.ActivateProviderAsync();
                activated.IsError.Should().BeFalse(activated.Message);
            }

            var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            {
                HyperDriveMode = HyperDriveModes.V2,
                StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false },
                Email = new EmailSettings { DisableAllEmails = true },
                Security = new SecuritySettings { AvatarPassword = new EncryptionSettings { BCryptEncryptionEnabled = true } },
                SubscriptionConfig = new() { PlanType = "Gold" }
            } };
            var runtime = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = true };
            runtime.RegisterProvider(primary);
            runtime.RegisterProvider(replica);
            runtime.SetAndActivateCurrentStorageProvider(primary).IsError.Should().BeFalse();
            runtime.SetAndReplaceAutoReplicationListForProviders(new[]
            {
                new EnumValue<ProviderType>(ProviderType.LocalFileOASIS), new EnumValue<ProviderType>(ProviderType.SQLLiteDBOASIS)
            }).IsError.Should().BeFalse();

            await verify(new Rig(primary, replica, new AvatarManager(primary, dna, runtime)));
            await replica.DeActivateProviderAsync();
            await primary.DeActivateProviderAsync();
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    private sealed record Rig(IOASISStorageProvider Primary, IOASISStorageProvider Replica, AvatarManager Avatars)
    {
        /// <summary>The same avatar and wallet in both stores; only the replica's copy of the wallet has its key.</summary>
        public async Task<(Guid AvatarId, Guid WalletId)> SeedAsync()
        {
            Guid id = Guid.NewGuid(), walletId = Guid.NewGuid();
            string password = BCrypt.Net.BCrypt.HashPassword(id.ToString("N"), 4);
            Guid versionId = Guid.NewGuid();

            foreach (IOASISStorageProvider store in new[] { Primary, Replica })
            {
                bool hasKey = ReferenceEquals(store, Replica);
                var seeded = await store.SaveAvatarAsync(new Avatar
                {
                    Id = id, Username = "owner-" + id.ToString("N"), Email = id.ToString("N") + "@example.test", FirstName = "Original",
                    IsActive = true, CreatedDate = DateTime.UtcNow, Version = 1, VersionId = versionId, Password = password,
                    AvatarType = new EnumValue<AvatarType>(AvatarType.User), RefreshTokens = new List<RefreshToken>(),
                    ProviderWallets = new WalletMap { [Chain] = new List<IProviderWallet> { new ProviderWallet
                    {
                        WalletId = walletId, Name = "main", ProviderType = Chain, IsDefaultWallet = true, WalletAddress = "address", PublicKey = "public-key",
                        PrivateKey = hasKey ? Key : null, SecretRecoveryPhrase = hasKey ? Phrase : null
                    } } }
                });
                seeded.IsError.Should().BeFalse(seeded.Message);
            }

            return (id, walletId);
        }
    }
}
