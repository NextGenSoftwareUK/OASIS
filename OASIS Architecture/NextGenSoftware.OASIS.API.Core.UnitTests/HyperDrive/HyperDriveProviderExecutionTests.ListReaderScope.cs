using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

/// <summary>
/// The holon list loaders return what their reader may see on every path (Legacy and V2, sync and async). No reader
/// (Guid.Empty) is an anonymous read that sees public holons only; OASIS's own internal reads say so with systemRead.
/// </summary>
public sealed partial class HyperDriveProviderExecutionTests
{
    public static IEnumerable<object[]> ListRoutes()
    {
        foreach (var route in new[] { "all", "parent", "metadata", "metadata-pairs" })
            foreach (var mode in new[] { HyperDriveModes.Legacy, HyperDriveModes.V2 })
                foreach (var asynchronous in new[] { false, true })
                    yield return new object[] { route, mode, asynchronous };
    }

    [Theory]
    [MemberData(nameof(ListRoutes))]
    public async Task ListLoadWithoutAReaderReturnsOnlyPublicHolons(string route, string mode, bool asynchronous)
    {
        var (manager, owner, privateHolon, publicHolon, parent) = CreateListFixture(mode);

        var anonymous = await LoadList(manager, route, asynchronous, parent);
        Assert.False(anonymous.IsError, anonymous.Message);
        Assert.Equal(new[] { publicHolon.Id }, anonymous.Result.Select(holon => holon.Id));

        var stranger = await LoadList(manager, route, asynchronous, parent, avatarId: Guid.NewGuid(), includePublic: true);
        Assert.Equal(new[] { publicHolon.Id }, stranger.Result.Select(holon => holon.Id));

        var ownerView = await LoadList(manager, route, asynchronous, parent, avatarId: owner, includePublic: true);
        Assert.Equal(new[] { privateHolon.Id, publicHolon.Id }, ownerView.Result.Select(holon => holon.Id));
    }

    [Theory]
    [MemberData(nameof(ListRoutes))]
    public async Task SystemReadReturnsEveryStoredHolon(string route, string mode, bool asynchronous)
    {
        var (manager, _, privateHolon, publicHolon, parent) = CreateListFixture(mode);

        var system = await LoadList(manager, route, asynchronous, parent, systemRead: true);

        Assert.False(system.IsError, system.Message);
        Assert.Equal(new[] { privateHolon.Id, publicHolon.Id }, system.Result.Select(holon => holon.Id));
    }

    private static async Task<OASISResult<IEnumerable<IHolon>>> LoadList(HolonManager manager, string route, bool asynchronous,
        Guid parent, Guid avatarId = default, bool includePublic = false, bool systemRead = false)
    {
        var pairs = new Dictionary<string, string> { ["kind"] = "list-scope" };
        return (route, asynchronous) switch
        {
            ("all", false) => manager.LoadAllHolons(cache: false, avatarId: avatarId, includePublic: includePublic, systemRead: systemRead),
            ("all", true) => await manager.LoadAllHolonsAsync(avatarId: avatarId, includePublic: includePublic, systemRead: systemRead),
            ("parent", false) => manager.LoadHolonsForParent(parent, avatarId: avatarId, includePublic: includePublic, systemRead: systemRead),
            ("parent", true) => await manager.LoadHolonsForParentAsync(parent, avatarId: avatarId, includePublic: includePublic, systemRead: systemRead),
            ("metadata", false) => manager.LoadHolonsByMetaData("kind", "list-scope", avatarId: avatarId, includePublic: includePublic, systemRead: systemRead),
            ("metadata", true) => await manager.LoadHolonsByMetaDataAsync("kind", "list-scope", avatarId: avatarId, includePublic: includePublic, systemRead: systemRead),
            ("metadata-pairs", false) => manager.LoadHolonsByMetaData(pairs, MetaKeyValuePairMatchMode.All, avatarId: avatarId, includePublic: includePublic, systemRead: systemRead),
            _ => await manager.LoadHolonsByMetaDataAsync(pairs, MetaKeyValuePairMatchMode.All, avatarId: avatarId, includePublic: includePublic, systemRead: systemRead)
        };
    }

    private static (HolonManager Manager, Guid Owner, Holon Private, Holon Public, Guid Parent) CreateListFixture(string mode)
    {
        var owner = Guid.NewGuid();
        var parent = Guid.NewGuid();
        var privateHolon = new Holon { Id = Guid.NewGuid(), Name = "private conversation title", ParentHolonId = parent, CreatedByAvatarId = owner };
        var publicHolon = new Holon { Id = Guid.NewGuid(), Name = "public quest", ParentHolonId = parent, CreatedByAvatarId = owner, IsPublic = true };
        IEnumerable<IHolon> Stored() => new IHolon[] { privateHolon, publicHolon };

        var provider = CreateActiveProvider(ProviderType.SQLLiteDBOASIS, "list-scope");
        provider.CallBase = true; // the storage contract's scoped defaults delegate to the setups below
        provider.Setup(value => value.ActivateProvider()).Returns(new OASISResult<bool>(true));
        provider.Setup(value => value.ActivateProviderAsync()).ReturnsAsync(new OASISResult<bool>(true));
        provider.Setup(value => value.LoadAllHolons(It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .Returns(() => new OASISResult<IEnumerable<IHolon>>(Stored()));
        provider.Setup(value => value.LoadAllHolonsAsync(It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .ReturnsAsync(() => new OASISResult<IEnumerable<IHolon>>(Stored()));
        provider.Setup(value => value.LoadHolonsForParent(parent, It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .Returns(() => new OASISResult<IEnumerable<IHolon>>(Stored()));
        provider.Setup(value => value.LoadHolonsForParentAsync(parent, It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .ReturnsAsync(() => new OASISResult<IEnumerable<IHolon>>(Stored()));
        provider.Setup(value => value.LoadHolonsByMetaData("kind", "list-scope", It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .Returns(() => new OASISResult<IEnumerable<IHolon>>(Stored()));
        provider.Setup(value => value.LoadHolonsByMetaDataAsync("kind", "list-scope", It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .ReturnsAsync(() => new OASISResult<IEnumerable<IHolon>>(Stored()));
        provider.Setup(value => value.LoadHolonsByMetaData(It.Is<Dictionary<string, string>>(pairs => pairs.ContainsKey("kind")), It.IsAny<MetaKeyValuePairMatchMode>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .Returns(() => new OASISResult<IEnumerable<IHolon>>(Stored()));
        provider.Setup(value => value.LoadHolonsByMetaDataAsync(It.Is<Dictionary<string, string>>(pairs => pairs.ContainsKey("kind")), It.IsAny<MetaKeyValuePairMatchMode>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .ReturnsAsync(() => new OASISResult<IEnumerable<IHolon>>(Stored()));

        var dna = CreateDna(mode);
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
        providers.RegisterProvider(provider.Object);
        Assert.False(providers.SetAndActivateCurrentStorageProvider(provider.Object).IsError);
        return (new HolonManager(null, dna, providers), owner, privateHolon, publicHolon, parent);
    }
}
