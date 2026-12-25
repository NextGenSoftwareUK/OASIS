using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

public sealed partial class PublicStoreAccountRecordTests
{
    public static TheoryData<string, bool> Modes => new()
    {
        { HyperDriveModes.V2, true }, { HyperDriveModes.V2, false }, { HyperDriveModes.Legacy, true }, { HyperDriveModes.Legacy, false }
    };

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task WalletsSavedNamingALocalPublicStoreStayPrivateAndAreLoadedBackByTheSameName(string mode, bool sync)
    {
        using var outside = new LocalOutsideRig(mode);

        var saved = sync
            ? outside.Wallets.SaveProviderWalletsForAvatarById(outside.Account.Id, outside.Account.ProviderWallets, ProviderType.HoloOASIS)
            : await outside.Wallets.SaveProviderWalletsForAvatarByIdAsync(outside.Account.Id, outside.Account.ProviderWallets, ProviderType.HoloOASIS);

        Assert.False(saved.IsError, saved.Message);
        outside.List.Verify(x => x.SaveProviderWalletsForAvatarById(It.IsAny<Guid>(), It.IsAny<Dictionary<ProviderType, List<IProviderWallet>>>()), Times.Never);
        outside.List.Verify(x => x.SaveProviderWalletsForAvatarByIdAsync(It.IsAny<Guid>(), It.IsAny<Dictionary<ProviderType, List<IProviderWallet>>>()), Times.Never);
        Assert.Equal("address", Assert.Single(await outside.LoadAsync(sync)).WalletAddress);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AnEarlierWalletInTheLocalPublicStoreIsStillFoundAndNoneIsListedTwice(string mode, bool sync)
    {
        using var outside = new LocalOutsideRig(mode);
        var inBoth = outside.Account.ProviderWallets[Chain].Single();
        outside.Earlier[Chain] = new()
        {
            new ProviderWallet { Id = inBoth.Id, WalletId = inBoth.WalletId, ProviderType = Chain, WalletAddress = inBoth.WalletAddress },
            new ProviderWallet { Id = Guid.NewGuid(), ProviderType = Chain, WalletAddress = "earlier-address" }
        };

        var loaded = await outside.LoadAsync(sync);

        Assert.Equal(new[] { "address", "earlier-address" }, loaded.Select(x => x.WalletAddress).OrderBy(x => x));
        Assert.Single(outside.Account.ProviderWallets[Chain]); // a load does not change the account's own list
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AnEarlierDefaultWalletNeverAddsASecondDefaultToItsChain(string mode, bool sync)
    {
        using var outside = new LocalOutsideRig(mode);
        outside.Earlier[Chain] = new()
        {
            new ProviderWallet { Id = Guid.NewGuid(), ProviderType = Chain, WalletAddress = "earlier-default", IsDefaultWallet = true },
            new ProviderWallet { Id = Guid.NewGuid(), ProviderType = Chain, WalletAddress = "earlier-other", IsDefaultWallet = true }
        };

        var loaded = await outside.LoadAsync(sync);

        Assert.Equal(3, loaded.Count);
        Assert.Equal("address", Assert.Single(loaded, x => x.IsDefaultWallet).WalletAddress);
    }

    // Nothing is named, and the local public store is the current one. HyperDrive V2 only: a Legacy load that names no
    // store switches back to the configured main store first.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnEarlierWalletIsFoundWhenTheLocalPublicStoreIsTheCurrentOne(bool sync)
    {
        using var outside = new LocalOutsideRig(HyperDriveModes.V2);
        outside.Earlier[Chain] = new() { new ProviderWallet { Id = Guid.NewGuid(), ProviderType = Chain, WalletAddress = "earlier-address" } };
        outside.MakeCurrent();

        var loaded = await outside.LoadAsync(sync, ProviderType.Default);

        Assert.Contains("earlier-address", loaded.Select(x => x.WalletAddress));
    }

    /// <summary>An account in the private main store, and a local store that does not declare itself private, as HoloOASIS does not.</summary>
    private sealed class LocalOutsideRig : IDisposable
    {
        public readonly Avatar Account = Create();
        public readonly Dictionary<ProviderType, List<IProviderWallet>> Earlier = new();
        public readonly Mock<IOASISLocalStorageProvider> List;
        public readonly WalletManager Wallets;
        private readonly Rig _rig;
        private readonly IOASISStorageProvider _store;

        public LocalOutsideRig(string mode)
        {
            _rig = new Rig(mode, configure: (main, type) =>
            {
                main.Setup(p => p.LoadAvatar(Account.Id, It.IsAny<int>())).Returns(() => new OASISResult<IAvatar>(Account));
                main.Setup(p => p.LoadAvatarAsync(Account.Id, It.IsAny<int>())).ReturnsAsync(() => new OASISResult<IAvatar>(Account));
            });
            var store = new Mock<IOASISStorageProvider>();
            List = store.As<IOASISLocalStorageProvider>();
            OASISResult<Dictionary<ProviderType, List<IProviderWallet>>> Read() => new(Earlier);
            List.Setup(x => x.LoadProviderWalletsForAvatarById(Account.Id)).Returns(Read);
            List.Setup(x => x.LoadProviderWalletsForAvatarByIdAsync(Account.Id)).ReturnsAsync(Read);
            store.SetupAllProperties();
            store.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.HoloOASIS);
            store.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.StorageLocalAndNetwork);
            store.Object.ProviderName = "HoloOASIS";
            store.Object.IsProviderActivated = true;
            store.Setup(x => x.LoadAvatar(Account.Id, It.IsAny<int>())).Returns(() => new OASISResult<IAvatar>(Account));
            store.Setup(x => x.LoadAvatarAsync(Account.Id, It.IsAny<int>())).ReturnsAsync(() => new OASISResult<IAvatar>(Account));
            _rig.Providers.RegisterProvider(_store = store.Object);
            Wallets = new WalletManager(_rig.Stores[Main], _rig.Dna, _rig.Providers, _rig.Avatars);
        }

        public void MakeCurrent() => Assert.False(_rig.Providers.SetAndActivateCurrentStorageProvider(_store).IsError);

        public async Task<List<IProviderWallet>> LoadAsync(bool sync, ProviderType named = ProviderType.HoloOASIS)
        {
            var loaded = sync
                ? Wallets.LoadProviderWalletsForAvatarById(Account.Id, providerTypeToLoadFrom: named)
                : await Wallets.LoadProviderWalletsForAvatarByIdAsync(Account.Id, providerTypeToLoadFrom: named);
            Assert.False(loaded.IsError, loaded.Message);
            return loaded.Result.Values.SelectMany(x => x).ToList();
        }

        public void Dispose() => _rig.Dispose();
    }
}
