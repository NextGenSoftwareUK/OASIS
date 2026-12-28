using NextGenSoftware.OASIS.API.Core.Interfaces.NFT;
using FluentAssertions;
using Moq;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;

/// <summary>
/// NFT, geo-NFT, collection and OLAND updates, deletes and burns act on a record id, so the managers must check that
/// the acting avatar created the record (or is a Wizard) before they change it or touch its children. Runs the real
/// NFTManager, OLandManager and HolonManager against a throwaway in-memory storage provider.
/// </summary>
[Collection("ProviderManagerSingleton")]
public sealed class NFTAndOLandOwnershipTests
{
    private static readonly Guid Owner = Guid.NewGuid();
    private static readonly Guid Other = Guid.NewGuid();
    private static readonly Guid Wizard = Guid.NewGuid();

    // ---- NFTs -----------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(HolonType.Web4NFT)]
    [InlineData(HolonType.Web4GeoNFT)]
    [InlineData(HolonType.Web3NFT)]
    [InlineData(HolonType.Web4NFTCollection)]
    [InlineData(HolonType.Web4GeoNFTCollection)]
    public async Task AnotherAvatarCannotDeleteAnNFTOrCollectionNorTouchItsChildren(HolonType type)
    {
        using var world = new World();
        var record = world.Seed(Owner, type);
        var before = world.Snapshot(record.Id);

        var result = await Delete(world.NFTs(Other), type, Other, record.Id);

        result.IsError.Should().BeTrue();
        result.ErrorCode.Should().Be(CallerHolonWrites.ForbiddenCode);
        world.Snapshot(record.Id).Should().Be(before);
        world.Writes.Should().Be(0);
        world.ChildLookups.Should().Be(0, "children must not be loaded, deleted or burnt before the parent is authorized");
    }

    [Theory]
    [InlineData(HolonType.Web4NFT)]
    [InlineData(HolonType.Web4NFTCollection)]
    public async Task TheOwnerAndAWizardCanDeleteAnNFTOrCollection(HolonType type)
    {
        using var world = new World();
        var mine = world.Seed(Owner, type);
        var anyones = world.Seed(Other, type);

        // The node signs a burn, so an owner who is not a Wizard deletes without one.
        var byOwner = await Delete(world.NFTs(Owner), type, Owner, mine.Id, burn: false);
        var byWizard = await Delete(world.NFTs(Wizard), type, Wizard, anyones.Id);

        byOwner.IsError.Should().BeFalse(byOwner.Message);
        byWizard.IsError.Should().BeFalse(byWizard.Message);
        world.IsDeleted(mine.Id).Should().BeTrue();
        world.IsDeleted(anyones.Id).Should().BeTrue();
    }

    [Theory]
    [InlineData(HolonType.Web4NFT)]
    [InlineData(HolonType.Web3NFT)]
    [InlineData(HolonType.Web4NFTCollection)]
    [InlineData(HolonType.Web4GeoNFTCollection)]
    public async Task ABurnTheNodeWouldSignNeedsAWizardAndNothingIsDeletedWithoutOne(HolonType type)
    {
        using var world = new World();
        var mine = world.Seed(Owner, type);
        var before = world.Snapshot(mine.Id);

        var result = await Delete(world.NFTs(Owner), type, Owner, mine.Id);

        result.IsError.Should().BeTrue();
        result.Message.Should().Contain(NFTManager.BurnRequiresWizardMessage);
        world.Snapshot(mine.Id).Should().Be(before);
        world.Writes.Should().Be(0);
    }

    [Fact]
    public async Task DeletingByTheWrongRecordTypeFindsNothing()
    {
        using var world = new World();
        var note = world.Seed(Owner, HolonType.Holon);

        var result = await world.NFTs(Owner).DeleteWeb4NFTAsync(Owner, note.Id);

        result.ErrorCode.Should().Be(OASISResultErrorCodes.RecordNotFound);
        world.Writes.Should().Be(0);
    }

    [Fact]
    public async Task AnUpdateNamingAnotherAvatarAsItsAuthorIsRefused()
    {
        using var world = new World();
        var nft = world.Seed(Owner, HolonType.Web4NFT);
        var before = world.Snapshot(nft.Id);

        // The acting avatar is the request's ModifiedByAvatarId (set from the authenticated caller by every API layer).
        var result = await world.NFTs(Other).UpdateWeb4NFTAsync(new UpdateWeb4NFTRequest { Id = nft.Id, ModifiedByAvatarId = Other, Title = "taken" });
        var collection = world.Seed(Owner, HolonType.Web4NFTCollection);
        var collectionResult = await world.NFTs(Other).UpdateWeb4NFTCollectionAsync(new UpdateWeb4NFTCollectionRequest { Id = collection.Id, ModifiedBy = Other, Title = "taken" });

        result.ErrorCode.Should().Be(CallerHolonWrites.ForbiddenCode);
        collectionResult.ErrorCode.Should().Be(CallerHolonWrites.ForbiddenCode);
        world.Snapshot(nft.Id).Should().Be(before);
        world.Writes.Should().Be(0);
    }

    [Fact]
    public async Task AnUpdateWithNoNamedAuthorActsAsTheManagersAvatar()
    {
        using var world = new World();
        var nft = world.Seed(Owner, HolonType.Web4NFT);

        var result = await world.NFTs(Other).UpdateWeb4NFTAsync(new UpdateWeb4NFTRequest { Id = nft.Id, Title = "taken" });

        result.ErrorCode.Should().Be(CallerHolonWrites.ForbiddenCode);
        world.Writes.Should().Be(0);
    }

    // ---- OLAND ----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task AnotherAvatarCannotDeleteOrReplaceAnOLand()
    {
        using var world = new World();
        var oland = world.Seed(Owner, HolonType.OLand);
        var before = world.Snapshot(oland.Id);

        var deleted = await world.OLands(Other).DeleteOlandAsync(oland.Id, Other);
        var updated = await world.OLands(Other).UpdateOlandAsync(new Oland { Id = oland.Id, Price = 1 });

        deleted.ErrorCode.Should().Be(CallerHolonWrites.ForbiddenCode);
        updated.ErrorCode.Should().Be(CallerHolonWrites.ForbiddenCode);
        world.Snapshot(oland.Id).Should().Be(before);
        world.Writes.Should().Be(0);
    }

    [Fact]
    public async Task TheOwnerCanDeleteAnOLand()
    {
        using var world = new World();
        var oland = world.Seed(Owner, HolonType.OLand);

        var deleted = await world.OLands(Owner).DeleteOlandAsync(oland.Id, Owner);

        deleted.IsError.Should().BeFalse(deleted.Message);
        world.IsDeleted(oland.Id).Should().BeTrue();
    }

    [Fact]
    public async Task AnOLandUpdateWritesANewOLandVersionWithItsOwnId()
    {
        using var world = new World();
        var oland = world.Seed(Owner, HolonType.OLand);

        var updated = await world.OLands(Owner).UpdateOlandAsync(new Oland { Id = oland.Id, Price = 2 });

        updated.IsError.Should().BeFalse(updated.Message);
        var written = world.All().Where(h => h.Id != oland.Id).Should().ContainSingle().Subject;
        written.HolonType.Should().Be(HolonType.OLand);
        written.Id.Should().NotBe(Guid.Empty);
        written.MetaData[nameof(Oland.PreviousId)].ToString().Should().Be(oland.Id.ToString());
    }

    [Fact]
    public async Task AnotherAvatarCannotAddToOrRemoveFromACollection()
    {
        using var world = new World();
        var collection = world.Seed(Owner, HolonType.Web4NFTCollection);
        var geoCollection = world.Seed(Owner, HolonType.Web4GeoNFTCollection);
        var before = (world.Snapshot(collection.Id), world.Snapshot(geoCollection.Id));
        var nfts = world.NFTs(Other);
        var item = Guid.NewGuid();

        var added = await nfts.AddWeb4NFTToCollectionAsync(collection.Id, item);
        var removed = await nfts.RemoveWeb4NFTFromCollectionAsync(collection.Id, item);
        var geoAdded = await nfts.AddWeb4GeoNFTToCollectionAsync(geoCollection.Id, item);
        var geoRemoved = await nfts.RemoveWeb4GeoNFTFromCollectionAsync(geoCollection.Id, item);

        added.ErrorCode.Should().Be(CallerHolonWrites.ForbiddenCode);
        removed.ErrorCode.Should().Be(CallerHolonWrites.ForbiddenCode);
        geoAdded.ErrorCode.Should().Be(CallerHolonWrites.ForbiddenCode);
        geoRemoved.ErrorCode.Should().Be(CallerHolonWrites.ForbiddenCode);
        (world.Snapshot(collection.Id), world.Snapshot(geoCollection.Id)).Should().Be(before);
        world.Writes.Should().Be(0);
    }

    [Fact]
    public async Task TheOwnerCanAddToAndRemoveFromTheirCollection()
    {
        using var world = new World();
        var item = Guid.NewGuid();
        var empty = world.Seed(Owner, HolonType.Web4NFTCollection);
        // Stored as providers return it: the id list in MetaData as a JSON string.
        var holding = world.Seed(Owner, HolonType.Web4NFTCollection, nameof(Web4NFTCollection.Web4NFTIds), $"[\"{item}\"]");
        var nfts = world.NFTs(Owner);

        var added = await nfts.AddWeb4NFTToCollectionAsync(empty.Id, item);
        var removed = await nfts.RemoveWeb4NFTFromCollectionAsync(holding.Id, item);

        added.IsError.Should().BeFalse(added.Message);
        added.Result.Web4NFTIds.Should().Contain(item.ToString());
        removed.IsError.Should().BeFalse(removed.Message);
        removed.Result.Web4NFTIds.Should().NotContain(item.ToString());
    }

    [Fact]
    public async Task ACollectionUpdateIsSavedAsTheAvatarThatMadeIt()
    {
        // No process-wide logged-in avatar (a server has many callers): the save must use the authorised avatar.
        using var world = new World();
        var collection = world.Seed(Owner, HolonType.Web4NFTCollection);
        var geoCollection = world.Seed(Owner, HolonType.Web4GeoNFTCollection);
        var nfts = world.NFTs(Owner);

        var updated = await nfts.UpdateWeb4NFTCollectionAsync(new UpdateWeb4NFTCollectionRequest { Id = collection.Id, Title = "renamed" });
        var geoUpdated = await nfts.UpdateWeb4GeoNFTCollectionAsync(new NextGenSoftware.OASIS.API.Core.Objects.NFT.UpdateWeb4GeoNFTCollectionRequest { Id = geoCollection.Id, Title = "renamed" });

        updated.IsError.Should().BeFalse(updated.Message);
        geoUpdated.IsError.Should().BeFalse(geoUpdated.Message);
        world.Load(collection.Id).ModifiedByAvatarId.Should().Be(Owner);
        world.Load(geoCollection.Id).ModifiedByAvatarId.Should().Be(Owner);
    }

    [Fact]
    public void NoOverloadStoresABodySuppliedPurchaseRecord()
    {
        typeof(OLandManager).GetMethods().Where(m => m.Name == "PurchaseOlandAsync")
            .SelectMany(m => m.GetParameters()).Select(p => p.ParameterType)
            .Should().NotContain(typeof(IOLandPurchase));
    }

    [Fact]
    public async Task APriceThatWouldOverflowIsRefusedInsteadOfWrapping()
    {
        using var world = new World();

        var result = await world.OLands(Owner).GetOlandPriceAsync(252645136);

        result.IsError.Should().BeTrue();
        result.Result.Should().Be(0);
    }

    [Fact]
    public async Task OneMalformedOLandHolonDoesNotFailTheList()
    {
        using var world = new World();
        var good = world.SeedOLand(Owner, valid: true);
        world.SeedOLand(Owner, valid: false);

        var result = await world.OLands(Owner).LoadAllOlandsAsync();

        result.IsError.Should().BeFalse(result.Message);
        result.Result.Should().ContainSingle().Which.Id.Should().Be(good.Id);
        result.IsWarning.Should().BeTrue();
    }

    [Fact]
    public async Task AHolonThatIsNotAnOLandIsNotLoadedAsOne()
    {
        using var world = new World();
        var nft = world.Seed(Owner, HolonType.Web4NFT);

        var result = await world.OLands(Owner).LoadOlandAsync(nft.Id);

        result.IsError.Should().BeTrue();
    }

    [Fact]
    public async Task AnOlandSavedBeforeTheTypeWasStampedStillLoads()
    {
        using var world = new World();
        var legacy = world.SeedOLand(Owner, valid: true, HolonType.Default);

        var result = await world.OLands(Owner).LoadOlandAsync(legacy.Id);

        result.IsError.Should().BeFalse(result.Message);
        result.Result.Id.Should().Be(legacy.Id);
    }

    [Fact]
    public async Task AnNftHolonWithEveryOlandKeyIsNotLoadedAsAnOland()
    {
        using var world = new World();
        var imposter = world.SeedOLand(Owner, valid: true, HolonType.Web4NFT);

        var result = await world.OLands(Owner).LoadOlandAsync(imposter.Id);

        result.IsError.Should().BeTrue();
    }

    private static Task<OASISResult<bool>> Delete(NFTManager nfts, HolonType type, Guid actor, Guid id, bool burn = true) => type switch
    {
        HolonType.Web4NFT => nfts.DeleteWeb4NFTAsync(actor, id, burnChildWeb3NFTs: burn),
        HolonType.Web4GeoNFT => nfts.DeleteWeb4GeoNFTAsync(actor, id, burnChildWeb3NFTs: burn),
        HolonType.Web3NFT => nfts.DeleteWeb3NFTAsync(actor, id, burnWeb3NFT: burn),
        HolonType.Web4NFTCollection => nfts.DeleteWeb4NFTCollectionAsync(actor, id, deleteChildWeb4NFTs: true, deleteChildWeb3NFTs: true, burnChildWebNFTs: burn),
        HolonType.Web4GeoNFTCollection => nfts.DeleteWeb4GeoNFTCollectionAsync(actor, id, deleteChildWeb4GeoNFTs: true, deleteChildWeb3NFTs: true, burnChildWebNFTs: burn),
        _ => throw new ArgumentOutOfRangeException(nameof(type))
    };

    private sealed class World : IDisposable
    {
        private readonly Dictionary<Guid, (Type Type, string Json)> _store = new();
        private readonly Mock<IOASISStorageProvider> _provider = new();
        private static readonly JsonSerializerSettings Json = new() { ReferenceLoopHandling = ReferenceLoopHandling.Ignore };
        private readonly OASISDNA _dna;
        private readonly bool _loadBalancing;

        public int Writes;
        public int ChildLookups;

        public World()
        {
            _dna = new OASISDNA
            {
                OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
                {
                    StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false, ActivateProviderTimeOutSeconds = 5, ProviderMethodCallTimeOutSeconds = 10 }
                }
            };
            ProviderManager.Instance.OASISDNA = _dna;
            ProviderManager.Instance.UnRegisterProvider(ProviderType.MongoDBOASIS);
            ProviderManager.Instance.DefaultGlobalStorageProvider = null;
            ProviderManager.Instance.OverrideProviderType = false;
            // Reads go to this world's one store. With load balancing on, a lookup by avatar id (the Wizard check) picks
            // from the subscription-filtered balancing list, which this test DNA leaves empty.
            _loadBalancing = ProviderManager.Instance.IsAutoLoadBalanceEnabled;
            ProviderManager.Instance.IsAutoLoadBalanceEnabled = false;

            _provider.As<NextGenSoftware.OASIS.API.Core.Interfaces.IPrivateAccountStore>(); // as the real database providers are
            _provider.SetupAllProperties();
            _provider.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.MongoDBOASIS);
            _provider.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.Storage);
            _provider.Object.ProviderName = "nft-oland-ownership-test";
            _provider.Object.IsProviderActivated = true;
            _provider.Setup(x => x.ActivateProvider()).Returns(new OASISResult<bool>(true));
            _provider.Setup(x => x.ActivateProviderAsync()).ReturnsAsync(new OASISResult<bool>(true));

            _provider.Setup(x => x.SaveHolon(It.IsAny<IHolon>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>()))
                .Returns((IHolon h, bool a, bool b, int c, bool d, bool e) => new OASISResult<IHolon>(Write(h)) { IsSaved = true });
            _provider.Setup(x => x.SaveHolonAsync(It.IsAny<IHolon>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>()))
                .ReturnsAsync((IHolon h, bool a, bool b, int c, bool d, bool e) => new OASISResult<IHolon>(Write(h)) { IsSaved = true });
            _provider.Setup(x => x.DeleteHolon(It.IsAny<Guid>())).Returns((Guid id) => Remove(id));
            _provider.Setup(x => x.DeleteHolonAsync(It.IsAny<Guid>())).ReturnsAsync((Guid id) => Remove(id));
            _provider.Setup(x => x.LoadHolon(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .Returns((Guid id, bool a, bool b, int c, bool d, bool e, int v) => LoadById(id));
            _provider.Setup(x => x.LoadHolonAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .ReturnsAsync((Guid id, bool a, bool b, int c, bool d, bool e, int v) => LoadById(id));
            _provider.Setup(x => x.LoadHolonsForParent(It.IsAny<Guid>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .Returns(() => NoChildren());
            _provider.Setup(x => x.LoadHolonsForParentAsync(It.IsAny<Guid>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .ReturnsAsync(() => NoChildren());
            _provider.Setup(x => x.LoadHolonsByMetaData(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .Returns(() => NoChildren());
            _provider.Setup(x => x.LoadHolonsByMetaDataAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .ReturnsAsync(() => NoChildren());

            _provider.Setup(x => x.LoadAllHolonsAsync(It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .ReturnsAsync((HolonType t, bool a, bool r, int d, int c, bool o, bool f, int v) => new OASISResult<IEnumerable<IHolon>>(All().Where(h => h.HolonType == t).ToList()));

            var wizard = new Avatar { Id = Wizard, Username = "wizard", AvatarType = new EnumValue<AvatarType>(AvatarType.Wizard) };
            var user = new Avatar { Id = Other, Username = "other", AvatarType = new EnumValue<AvatarType>(AvatarType.User) };
            OASISResult<IAvatar> LoadAvatar(Guid id) => id == Wizard ? new OASISResult<IAvatar>(wizard)
                : id == Other ? new OASISResult<IAvatar>(user)
                : new OASISResult<IAvatar>(new Avatar { Id = id, Username = "owner", AvatarType = new EnumValue<AvatarType>(AvatarType.User) });
            _provider.Setup(x => x.LoadAvatar(It.IsAny<Guid>(), It.IsAny<int>())).Returns((Guid id, int v) => LoadAvatar(id));
            _provider.Setup(x => x.LoadAvatarAsync(It.IsAny<Guid>(), It.IsAny<int>())).ReturnsAsync((Guid id, int v) => LoadAvatar(id));
        }

        public void Dispose() => ProviderManager.Instance.IsAutoLoadBalanceEnabled = _loadBalancing;

        public NFTManager NFTs(Guid avatarId) => new(_provider.Object, avatarId, _dna);
        public OLandManager OLands(Guid avatarId) => new(NFTs(avatarId), _provider.Object, avatarId, _dna);

        public Holon Seed(Guid owner, HolonType type)
        {
            var holon = new Holon(type) { Id = Guid.NewGuid(), Name = type.ToString(), CreatedByAvatarId = owner };
            Put(holon);
            return holon;
        }

        public Holon SeedOLand(Guid owner, bool valid, HolonType type = HolonType.OLand)
        {
            var holon = new Holon(type) { Id = Guid.NewGuid(), Name = "OLand", CreatedByAvatarId = owner };
            holon.MetaData["Id"] = holon.Id.ToString();
            if (valid)
            {
                holon.MetaData["Discount"] = "0"; holon.MetaData["Price"] = "1"; holon.MetaData["IsRemoved"] = "false";
                holon.MetaData["OlandsCount"] = "1"; holon.MetaData["PreviousId"] = Guid.Empty.ToString();
                holon.MetaData["RightSize"] = "1"; holon.MetaData["TopSize"] = "1"; holon.MetaData["UnitOfMeasure"] = "m";
            }
            Put(holon);
            return holon;
        }

        public Holon Seed(Guid owner, HolonType type, string metaDataKey, object metaDataValue)
        {
            var holon = new Holon(type) { Id = Guid.NewGuid(), Name = type.ToString(), CreatedByAvatarId = owner };
            holon.MetaData[metaDataKey] = metaDataValue;
            Put(holon);
            return holon;
        }

        public string Snapshot(Guid id) => _store[id].Json;
        /// <summary>Soft-deleted (DeletedDate set) or removed from the store.</summary>
        public bool IsDeleted(Guid id) => !_store.ContainsKey(id) || Load(id).IsDeleted;
        public IHolon Load(Guid id) => (IHolon)JsonConvert.DeserializeObject(_store[id].Json, _store[id].Type, Json)!;
        public IEnumerable<IHolon> All() => _store.Keys.Select(Load).ToList();

        private OASISResult<IEnumerable<IHolon>> NoChildren()
        {
            ChildLookups++;
            return new OASISResult<IEnumerable<IHolon>>(new List<IHolon>());
        }

        private IHolon Write(IHolon holon)
        {
            Writes++;
            return Put(holon);
        }

        private OASISResult<IHolon> Remove(Guid id)
        {
            Writes++;
            if (!_store.TryGetValue(id, out var entry))
                return new OASISResult<IHolon> { IsError = true, Message = "No Holon Found.", ErrorCode = OASISResultErrorCodes.RecordNotFound };
            var holon = (IHolon)JsonConvert.DeserializeObject(entry.Json, entry.Type, Json)!;
            _store.Remove(id);
            return new OASISResult<IHolon>(holon);
        }

        private IHolon Put(IHolon holon)
        {
            if (holon.Id == Guid.Empty) holon.Id = Guid.NewGuid();
            _store[holon.Id] = (holon.GetType(), JsonConvert.SerializeObject(holon, Json));
            return holon;
        }

        private OASISResult<IHolon> LoadById(Guid id) =>
            _store.TryGetValue(id, out var e)
                ? new OASISResult<IHolon>((IHolon)JsonConvert.DeserializeObject(e.Json, e.Type, Json)!)
                : new OASISResult<IHolon> { IsError = true, Message = "No Holon Found.", ErrorCode = OASISResultErrorCodes.RecordNotFound };
    }
}
