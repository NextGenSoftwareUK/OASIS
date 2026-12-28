using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using CoreManagers = NextGenSoftware.OASIS.API.Core.Managers;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;

[Collection("NFT provider registry")]
public sealed class NFTImportOwnershipTests
{
    private readonly Guid _importer = Guid.NewGuid();
    private readonly Holon _other = new() { Id = Guid.NewGuid(), CreatedByAvatarId = Guid.NewGuid(), Name = "theirs" };
    private readonly List<IHolon> _saved = new();

    [Fact]
    public async Task AnImportedNFTCarryingAnotherHolonsIdBecomesTheImportersNewRecord()
    {
        var result = await Manager().ImportWeb4NFTAsync(_importer, new Web4NFT
        {
            Id = _other.Id, Title = "import", MintedByAvatarId = _other.CreatedByAvatarId,
            OnChainProvider = new EnumValue<ProviderType>(ProviderType.SolanaOASIS),
            OffChainProvider = new EnumValue<ProviderType>(ProviderType.None),
            NFTOffChainMetaType = new EnumValue<NFTOffChainMetaType>(NFTOffChainMetaType.OASIS),
            NFTStandardType = new EnumValue<NFTStandardType>(NFTStandardType.SPL)
        });

        Assert.False(result.IsError, result.Message);
        AssertOwnNewRecord(result.Result.Id);
        Assert.DoesNotContain("were imported!", result.Message);
    }

    [Fact]
    public async Task AnImportedGeoNFTCarryingAnotherHolonsIdBecomesTheImportersNewRecord()
    {
        var result = await Manager().ImportWeb4GeoNFTAsync(_importer, new Web4OASISGeoSpatialNFT
        {
            Id = _other.Id, Title = "import", MintedByAvatarId = _other.CreatedByAvatarId,
            OnChainProvider = new EnumValue<ProviderType>(ProviderType.SolanaOASIS),
            OffChainProvider = new EnumValue<ProviderType>(ProviderType.None),
            NFTOffChainMetaType = new EnumValue<NFTOffChainMetaType>(NFTOffChainMetaType.OASIS),
            NFTStandardType = new EnumValue<NFTStandardType>(NFTStandardType.SPL),
            GeoNFTMetaDataProvider = new EnumValue<ProviderType>(ProviderType.MongoDBOASIS)
        });

        Assert.False(result.IsError, result.Message);
        AssertOwnNewRecord(result.Result.Id);
        Assert.DoesNotContain("were imported!", result.Message);
    }

    private void AssertOwnNewRecord(Guid importedId)
    {
        var saved = Assert.Single(_saved);
        Assert.NotEqual(_other.Id, saved.Id);
        Assert.Equal(saved.Id, importedId);
        Assert.Equal(_importer, saved.CreatedByAvatarId);
        Assert.Equal("theirs", _other.Name);
    }

    private NFTManager Manager()
    {
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
        {
            HyperDriveMode = HyperDriveModes.V2,
            StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false,
                AutoFailOverEnabled = false, AutoReplicationEnabled = false, AutoLoadBalanceEnabled = false }
        }};
        var storage = new Mock<IOASISStorageProvider> { CallBase = true };
        storage.As<IPrivateAccountStore>();
        storage.SetupAllProperties();
        storage.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.LocalFileOASIS);
        storage.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.Storage);
        storage.Object.ProviderCapabilities = new List<EnumValue<ProviderCategory>>();
        storage.Object.ProviderName = "fixture";
        storage.Object.IsProviderActivated = true;
        storage.Setup(x => x.ActivateProvider()).Returns(new OASISResult<bool>(true));
        storage.Setup(x => x.ActivateProviderAsync()).ReturnsAsync(new OASISResult<bool>(true));
        storage.Setup(x => x.LoadHolonAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .ReturnsAsync((Guid id, bool _, bool _, int _, bool _, bool _, int _) => id == _other.Id
                ? new OASISResult<IHolon>(_other)
                : new OASISResult<IHolon> { IsError = true, ErrorCode = OASISResultErrorCodes.RecordNotFound });
        storage.Setup(x => x.LoadAvatarAsync(It.IsAny<Guid>(), It.IsAny<int>()))
            .ReturnsAsync(new OASISResult<IAvatar> { IsError = true, ErrorCode = OASISResultErrorCodes.RecordNotFound });
        storage.Setup(x => x.SaveHolonAsync(It.IsAny<IHolon>(), true, true, 0, true, false))
            .ReturnsAsync((IHolon holon, bool _, bool _, int _, bool _, bool _) =>
            {
                _saved.Add(holon);
                return new OASISResult<IHolon>(holon);
            });
        var registry = new CoreManagers.ProviderManager(null!, dna);
        registry.RegisterProvider(storage.Object);
        Assert.False(registry.SetAndActivateCurrentStorageProvider(storage.Object).IsError);
        var manager = new NFTManager((IOASISStorageProvider)null!, _importer, dna);
        manager.Data = new CoreManagers.HolonManager(storage.Object, dna, registry);
        return manager;
    }
}
