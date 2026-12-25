using Moq;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.STAR.DNA;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;

/// <summary>
/// A real OAPPManager over an in-memory holon store: the storage provider keeps holons in a dictionary, everything
/// else (create, publish, download, install) is the shipping manager code. Like a database, the store keeps its own copy
/// of each saved holon and hands out copies, so a change to a loaded object is never stored unless it is saved.
/// </summary>
internal static class StarnetTestManagers
{
    private static readonly JsonSerializerSettings CopySettings = new() { ReferenceLoopHandling = ReferenceLoopHandling.Ignore, TypeNameHandling = TypeNameHandling.None };

    /// <summary>A detached copy of a holon, as a database stores it and returns it.</summary>
    internal static IHolon Stored(IHolon holon)
        => holon == null ? null : (IHolon)JsonConvert.DeserializeObject(JsonConvert.SerializeObject(holon, CopySettings), holon.GetType(), CopySettings);

    internal static OAPPManager OAPPManager(Guid avatarId, Dictionary<Guid, IHolon> holons, out IOASISStorageProvider storageProvider, out OASISDNA oasisDna)
    {
        // Like a real provider, every stored holon carries the revision its store last acknowledged, and a conditional
        // write commits only while the stored revision is still the one the writer read.
        // The revision lives on the stored copy itself, so every manager sharing the store sees it.
        IHolon Load(IHolon h) => Stored(h);
        OASISResult<IHolon> Save(IHolon holon)
        {
            var copy = Stored(holon);
            CosmicConcurrency.SetProviderRevisionId(copy, ProviderType.MongoDBOASIS, Guid.NewGuid());
            holons[holon.Id] = copy;
            return new(Stored(copy)) { IsSaved = true };
        }
        OASISResult<IEnumerable<IHolon>> Find(Func<IHolon, bool> match, HolonType type) => new(holons.Values
            .Where(h => (type == HolonType.All || h.HolonType == type) && match(h)).Select(Load).ToList()) { IsLoaded = true };
        OASISResult<IEnumerable<IHolon>> ConditionalWrite(ConditionalHolonWriteRequest request)
        {
            foreach (var condition in request.Write.Conditions)
            {
                Guid? actual = holons.TryGetValue(condition.HolonId, out var existing) ? CosmicConcurrency.GetProviderRevisionId(existing, ProviderType.MongoDBOASIS) : null;
                if (actual != condition.ExpectedRevisionId)
                    return new OASISResult<IEnumerable<IHolon>> { IsError = true, ErrorCode = CosmicConcurrencyException.Code, Message = "The record changed." };
            }
            foreach (var root in request.Roots) Save(root);
            return new OASISResult<IEnumerable<IHolon>>(request.Roots.Select(Load).ToList()) { IsSaved = true };
        }
        static bool Has(IHolon h, string key, string value) => h.MetaData.TryGetValue(key, out var v) && v?.ToString() == value;
        var avatar = new OASISResult<IAvatar>(new Avatar { Id = avatarId, Username = "author", Email = "author@example.org",
            AvatarType = new EnumValue<AvatarType>(AvatarType.User) }) { IsLoaded = true };

        var provider = new Mock<IOASISStorageProvider>();
        provider.As<NextGenSoftware.OASIS.API.Core.Interfaces.IPrivateAccountStore>(); // as the real database providers are
        provider.SetupAllProperties();
        var conditional = provider.As<IConditionalHolonStorageProvider>();
        conditional.Setup(p => p.ExecuteConditionalHolonWriteAsync(It.IsAny<ConditionalHolonWriteRequest>(), It.IsAny<System.Threading.CancellationToken>()))
            .ReturnsAsync((ConditionalHolonWriteRequest request, System.Threading.CancellationToken _) => ConditionalWrite(request));
        conditional.Setup(p => p.ExecuteConditionalHolonWrite(It.IsAny<ConditionalHolonWriteRequest>())).Returns((ConditionalHolonWriteRequest request) => ConditionalWrite(request));
        provider.SetupGet(p => p.ProviderType).Returns(new EnumValue<ProviderType>(ProviderType.MongoDBOASIS));
        provider.SetupGet(p => p.ProviderCategory).Returns(new EnumValue<ProviderCategory>(ProviderCategory.Storage));
        provider.SetupGet(p => p.ProviderName).Returns("fixture");
        provider.SetupGet(p => p.IsProviderActivated).Returns(true);
        provider.Setup(p => p.LoadAvatarAsync(It.IsAny<Guid>(), It.IsAny<int>())).ReturnsAsync(avatar);
        provider.Setup(p => p.LoadAvatar(It.IsAny<Guid>(), It.IsAny<int>())).Returns(avatar);
        provider.Setup(p => p.SaveHolonAsync(It.IsAny<IHolon>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>()))
            .ReturnsAsync((IHolon h, bool _, bool _, int _, bool _, bool _) => Save(h));
        provider.Setup(p => p.SaveHolon(It.IsAny<IHolon>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>()))
            .Returns((IHolon h, bool _, bool _, int _, bool _, bool _) => Save(h));
        provider.Setup(p => p.LoadHolonAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .ReturnsAsync((Guid id, bool _, bool _, int _, bool _, bool _, int _) => new OASISResult<IHolon>(Load(holons.GetValueOrDefault(id))) { IsLoaded = holons.ContainsKey(id) });
        provider.Setup(p => p.LoadHolon(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .Returns((Guid id, bool _, bool _, int _, bool _, bool _, int _) => new OASISResult<IHolon>(Load(holons.GetValueOrDefault(id))) { IsLoaded = holons.ContainsKey(id) });
        provider.Setup(p => p.LoadHolonsForParentAsync(It.IsAny<Guid>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .ReturnsAsync((Guid parent, HolonType type, bool _, bool _, int _, int _, bool _, bool _, int _) => Find(h => h.ParentHolonId == parent, type));
        provider.Setup(p => p.LoadHolonsForParent(It.IsAny<Guid>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .Returns((Guid parent, HolonType type, bool _, bool _, int _, int _, bool _, bool _, int _) => Find(h => h.ParentHolonId == parent, type));
        provider.Setup(p => p.LoadAllHolonsAsync(It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .ReturnsAsync((HolonType type, bool _, bool _, int _, int _, bool _, bool _, int _) => Find(_ => true, type));
        provider.Setup(p => p.LoadAllHolons(It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .Returns((HolonType type, bool _, bool _, int _, int _, bool _, bool _, int _) => Find(_ => true, type));
        provider.Setup(p => p.LoadHolonsByMetaDataAsync(It.IsAny<string>(),It.IsAny<string>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .ReturnsAsync((string key, string value, HolonType type, bool _, bool _, int _, int _, bool _, bool _, int _) => Find(h => Has(h, key, value), type));
        provider.Setup(p => p.LoadHolonsByMetaData(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .Returns((string key, string value, HolonType type, bool _, bool _, int _, int _, bool _, bool _, int _) => Find(h => Has(h, key, value), type));
        provider.Setup(p => p.LoadHolonsByMetaDataAsync(It.IsAny<Dictionary<string, string>>(), It.IsAny<MetaKeyValuePairMatchMode>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .ReturnsAsync((Dictionary<string, string> pairs, MetaKeyValuePairMatchMode _, HolonType type, bool _, bool _, int _, int _, bool _, bool _, int _) => Find(h => pairs.All(p => Has(h, p.Key, p.Value)), type));
        provider.Setup(p => p.LoadHolonsByMetaData(It.IsAny<Dictionary<string, string>>(), It.IsAny<MetaKeyValuePairMatchMode>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .Returns((Dictionary<string, string> pairs, MetaKeyValuePairMatchMode _, HolonType type, bool _, bool _, int _, int _, bool _, bool _, int _) => Find(h => pairs.All(p => Has(h, p.Key, p.Value)), type));

        var dna = new OASISDNA();
        dna.OASIS.HyperDriveMode = HyperDriveModes.Legacy;
        dna.OASIS.StorageProviders = new StorageProviderSettings { ProviderMethodCallTimeOutSeconds = 30 };
        dna.OASIS.Security ??= new SecuritySettings();
        var routing = ProviderManager.Instance;
        routing.OASISDNA = dna;
        routing.IsAutoFailOverEnabled = routing.IsAutoReplicationEnabled = routing.IsAutoLoadBalanceEnabled = false;
        routing.UnRegisterProvider(ProviderType.MongoDBOASIS);
        Assert.True(routing.RegisterProvider(provider.Object));
        Assert.False(routing.SetAndActivateCurrentStorageProvider(provider.Object).IsError);
        typeof(AvatarManager).GetField("_instance", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.SetValue(null, null);
        (storageProvider, oasisDna) = (provider.Object, dna);
        return new OAPPManager(provider.Object, avatarId, new STARDNA(), dna);
    }
}
