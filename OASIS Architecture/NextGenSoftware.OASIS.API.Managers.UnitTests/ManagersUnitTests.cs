using System.Reflection;
using FluentAssertions;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Managers.UnitTests;

public class ManagersUnitTests
{
    private const ProviderType Configured = ProviderType.MongoDBOASIS;

    private static TManager Create<TManager>(Func<IOASISStorageProvider, OASISDNA, TManager> create)
    {
        var provider = new Mock<IOASISStorageProvider>();
        provider.SetupAllProperties();
        provider.Object.ProviderType = new EnumValue<ProviderType>(Configured);
        provider.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.Storage);
        provider.Object.ProviderName = "fixture";
        provider.Object.IsProviderActivated = true;
        return create(provider.Object, new OASISDNA());
    }

    // The provider an operation runs on: the one the caller names, or else the one the manager was built with.
    // ONODE managers run their operations through the HolonManager they were built with.
    private static ProviderType ProviderFor(object manager, ProviderType requested)
        => (ProviderType)typeof(NextGenSoftware.OASIS.API.Core.Managers.OASISManager)
            .GetMethod("ResolveProviderType", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(manager is NextGenSoftware.OASIS.API.ONODE.Core.Managers.OASISManager onode ? onode.Data : manager, new object[] { requested })!;

    [Fact]
    public void AvatarManager_Should_Initialize_Successfully()
    {
        var manager = Create((provider, dna) => new AvatarManager(provider, dna));

        manager.Should().NotBeNull();
        ProviderFor(manager, ProviderType.Default).Should().Be(Configured);
    }

    [Fact]
    public void HolonManager_Should_Initialize_Successfully()
    {
        var manager = Create((provider, dna) => new HolonManager(provider, dna));

        manager.Should().NotBeNull();
        ProviderFor(manager, ProviderType.Default).Should().Be(Configured);
    }

    [Fact]
    public void KeyManager_Should_Initialize_Successfully()
    {
        var manager = Create((provider, dna) => new KeyManager(provider, dna));

        manager.Should().NotBeNull();
        ProviderFor(manager, ProviderType.Default).Should().Be(Configured);
    }

    [Fact]
    public void MapManager_Should_Initialize_Successfully()
    {
        var manager = Create((provider, dna) => new MapManager(provider, Guid.NewGuid(), dna));

        manager.Should().NotBeNull();
        ProviderFor(manager, ProviderType.Default).Should().Be(Configured);
    }

    [Fact]
    public void NFTManager_Should_Initialize_Successfully()
    {
        var manager = Create((provider, dna) => new NFTManager(provider, Guid.NewGuid(), dna));

        manager.Should().NotBeNull();
        ProviderFor(manager, ProviderType.Default).Should().Be(Configured);
    }

    [Fact]
    public void SearchManager_Should_Initialize_Successfully()
    {
        var manager = Create((provider, dna) => new SearchManager(provider, dna));

        manager.Should().NotBeNull();
        ProviderFor(manager, ProviderType.Default).Should().Be(Configured);
    }

    [Fact]
    public void WalletManager_Should_Initialize_Successfully()
    {
        var manager = Create((provider, dna) => new WalletManager(provider, dna));

        manager.Should().NotBeNull();
        ProviderFor(manager, ProviderType.Default).Should().Be(Configured);
    }

    [Fact]
    public void AvatarManager_Should_Handle_Provider_Type_Changes()
    {
        var manager = Create((provider, dna) => new AvatarManager(provider, dna));

        ProviderFor(manager, ProviderType.EthereumOASIS).Should().Be(ProviderType.EthereumOASIS);
        ProviderFor(manager, ProviderType.Default).Should().Be(Configured);
    }

    [Fact]
    public void HolonManager_Should_Handle_Provider_Type_Changes()
    {
        var manager = Create((provider, dna) => new HolonManager(provider, dna));

        ProviderFor(manager, ProviderType.ArbitrumOASIS).Should().Be(ProviderType.ArbitrumOASIS);
        ProviderFor(manager, ProviderType.Default).Should().Be(Configured);
    }

    [Fact]
    public void KeyManager_Should_Handle_Provider_Type_Changes()
    {
        var manager = Create((provider, dna) => new KeyManager(provider, dna));

        ProviderFor(manager, ProviderType.IPFSOASIS).Should().Be(ProviderType.IPFSOASIS);
        ProviderFor(manager, ProviderType.Default).Should().Be(Configured);
    }

    [Fact]
    public void MapManager_Should_Handle_Provider_Type_Changes()
    {
        var manager = Create((provider, dna) => new MapManager(provider, Guid.NewGuid(), dna));

        ProviderFor(manager, ProviderType.SolanaOASIS).Should().Be(ProviderType.SolanaOASIS);
        ProviderFor(manager, ProviderType.Default).Should().Be(Configured);
    }

    [Fact]
    public void NFTManager_Should_Handle_Provider_Type_Changes()
    {
        var manager = Create((provider, dna) => new NFTManager(provider, Guid.NewGuid(), dna));

        ProviderFor(manager, ProviderType.PolygonOASIS).Should().Be(ProviderType.PolygonOASIS);
        ProviderFor(manager, ProviderType.Default).Should().Be(Configured);
    }

    [Fact]
    public void SearchManager_Should_Handle_Provider_Type_Changes()
    {
        var manager = Create((provider, dna) => new SearchManager(provider, dna));

        ProviderFor(manager, ProviderType.Neo4jOASIS).Should().Be(ProviderType.Neo4jOASIS);
        ProviderFor(manager, ProviderType.Default).Should().Be(Configured);
    }

    [Fact]
    public void WalletManager_Should_Handle_Provider_Type_Changes()
    {
        var manager = Create((provider, dna) => new WalletManager(provider, dna));

        ProviderFor(manager, ProviderType.SQLLiteDBOASIS).Should().Be(ProviderType.SQLLiteDBOASIS);
        ProviderFor(manager, ProviderType.Default).Should().Be(Configured);
    }
}
