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
    // A local wallet store that does not declare itself private, as HoloOASIS does not.
    [Theory]
    [InlineData(HyperDriveModes.V2, true)]
    [InlineData(HyperDriveModes.V2, false)]
    [InlineData(HyperDriveModes.Legacy, true)]
    [InlineData(HyperDriveModes.Legacy, false)]
    public async Task ALocalStoreThatIsNotPrivateIsNeverHandedWalletKeys(string mode, bool sync)
    {
        using var rig = new Rig(mode);
        var store = new Mock<IOASISStorageProvider>();
        Mock<IOASISLocalStorageProvider> local = store.As<IOASISLocalStorageProvider>();
        store.SetupGet(x => x.ProviderType).Returns(new EnumValue<ProviderType>(ProviderType.HoloOASIS));
        store.SetupGet(x => x.ProviderCategory).Returns(new EnumValue<ProviderCategory>(ProviderCategory.StorageLocalAndNetwork));
        store.SetupGet(x => x.ProviderName).Returns("HoloOASIS");
        store.SetupProperty(x => x.IsProviderActivated, true);
        rig.Providers.RegisterProvider(store.Object);
        Avatar avatar = Create();
        var manager = new WalletManager(rig.Stores[Main], rig.Dna, rig.Providers, rig.Avatars);

        var saved = sync
            ? manager.SaveProviderWalletsForAvatarById(avatar.Id, avatar.ProviderWallets, ProviderType.HoloOASIS)
            : await manager.SaveProviderWalletsForAvatarByIdAsync(avatar.Id, avatar.ProviderWallets, ProviderType.HoloOASIS);

        local.Verify(x => x.SaveProviderWalletsForAvatarById(It.IsAny<Guid>(), It.IsAny<Dictionary<ProviderType, List<IProviderWallet>>>()), Times.Never);
        local.Verify(x => x.SaveProviderWalletsForAvatarByIdAsync(It.IsAny<Guid>(), It.IsAny<Dictionary<ProviderType, List<IProviderWallet>>>()), Times.Never);
        Assert.True(saved.IsError);
        Assert.Equal("encrypted-key", avatar.ProviderWallets[Chain].Single().PrivateKey);
    }
}
