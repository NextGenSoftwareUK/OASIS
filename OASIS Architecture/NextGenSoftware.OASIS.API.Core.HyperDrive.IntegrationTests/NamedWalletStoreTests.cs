using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.LocalFileOASIS;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests;

/// <summary>Wallets saved naming a real local store are loaded back naming the same store.</summary>
public sealed class NamedWalletStoreTests
{
    [Theory]
    [InlineData(ProviderType.LocalFileOASIS, false)]
    [InlineData(ProviderType.LocalFileOASIS, true)]
    [InlineData(ProviderType.SQLLiteDBOASIS, false)]
    [InlineData(ProviderType.SQLLiteDBOASIS, true)]
    public async Task WalletsSavedInANamedLocalStoreAreLoadedFromIt(ProviderType named, bool sync)
    {
        var folder = Directory.CreateTempSubdirectory("oasis-named-wallets-");
        IOASISStorageProvider store = named == ProviderType.LocalFileOASIS
            ? new LocalFileOASIS(storageDirectory: folder.FullName)
            : new SQLLiteDBOASIS($"Data Source={Path.Combine(folder.FullName, "wallets.db")};Pooling=False");
        try
        {
            var dna = new OASISDNA();
            dna.OASIS.HyperDriveMode = HyperDriveModes.Legacy;
            dna.OASIS.StorageProviders = new StorageProviderSettings { ProviderMethodCallTimeOutSeconds = 30 };
            var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
            providers.RegisterProvider(store).Should().BeTrue();
            (await providers.SetAndActivateCurrentStorageProviderAsync(store)).IsError.Should().BeFalse();
            var avatar = new Avatar { Id = Guid.NewGuid(), Username = "named-wallet-owner", Email = "named-wallet@example.invalid" };
            var savedAvatar = await store.SaveAvatarAsync(avatar);
            savedAvatar.IsError.Should().BeFalse(savedAvatar.Message);
            var wallets = new Dictionary<ProviderType, List<IProviderWallet>>
            {
                [ProviderType.SuiOASIS] = new() { new ProviderWallet { Id = Guid.NewGuid(), WalletId = Guid.NewGuid(), AvatarId = avatar.Id,
                    ProviderType = ProviderType.SuiOASIS, WalletAddress = "named-store-wallet", PrivateKey = "encrypted-key" } }
            };
            var manager = new WalletManager(store, dna, providers);

            var saved = sync ? manager.SaveProviderWalletsForAvatarById(avatar.Id, wallets, named)
                : await manager.SaveProviderWalletsForAvatarByIdAsync(avatar.Id, wallets, named);
            saved.IsError.Should().BeFalse(saved.Message);
            var loaded = sync ? manager.LoadProviderWalletsForAvatarById(avatar.Id, providerTypeToLoadFrom: named)
                : await manager.LoadProviderWalletsForAvatarByIdAsync(avatar.Id, providerTypeToLoadFrom: named);

            loaded.IsError.Should().BeFalse(loaded.Message);
            loaded.Result.Values.SelectMany(x => x).Should().ContainSingle().Which.WalletAddress.Should().Be("named-store-wallet");
        }
        finally
        {
            await store.DeActivateProviderAsync();
            folder.Delete(true);
        }
    }
}
