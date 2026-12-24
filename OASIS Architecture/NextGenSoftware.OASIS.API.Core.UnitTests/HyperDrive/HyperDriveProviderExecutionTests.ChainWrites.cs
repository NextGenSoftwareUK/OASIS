using FluentAssertions;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

public sealed partial class HyperDriveProviderExecutionTests
{
    private const string ChainWriteRefused = "HYPERDRIVE_CHAIN_WRITE_NOT_PERMITTED";

    private static IRequest[] ChainWrites(ProviderType store)
    {
        var holon = new Holon { Id = Guid.NewGuid(), Name = "record" };
        StorageOperationRequest Operation(string operation, object? payload = null) => new()
            { Operation = operation, HolonId = holon.Id, AvatarId = Guid.NewGuid(), Payload = payload!, PreferredProvider = store };
        return new IRequest[]
        {
            new SaveHolonRequest { Holon = holon, PreferredProvider = store },
            Operation("SaveHolon", holon), Operation("SaveHolons", new IHolon[] { holon }), Operation("DeleteHolon"),
            Operation("DeleteHolonByProviderKey"), Operation("Import", new IHolon[] { holon }), Operation("DeleteAvatar"),
            Operation("DeleteAvatarByUsername"), Operation("DeleteAvatarByEmail"), Operation("DeleteAvatarByProviderKey"),
            Operation("DeleteAvatarDetail"), Operation("DeleteAvatarDetailByUsername"), Operation("DeleteAvatarDetailByEmail"),
            Operation("SaveAvatarDetail", new AvatarDetail { Id = Guid.NewGuid() })
        };
    }

    private static (OASISHyperDrive Router, Mock<IOASISStorageProvider> Store, ProviderManager Manager) ChainNode(ProviderCategory category)
    {
        var store = CreateActiveProvider(ProviderType.SolanaOASIS, "store");
        store.Object.ProviderCategory = new EnumValue<ProviderCategory>(category);
        var manager = new ProviderManager(null, CreateDna(NextGenSoftware.OASIS.API.DNA.HyperDriveModes.V2)) { IsAutoFailOverEnabled = false };
        manager.RegisterProvider(store.Object);
        return (new OASISHyperDrive(manager), store, manager);
    }

    private static void Caller(Guid? id, AvatarType? type)
    {
        OASISRequestContext.CurrentAvatarId = id;
        OASISRequestContext.CurrentAvatar = type == null ? null : new Avatar { Id = id!.Value, AvatarType = new EnumValue<AvatarType>(type.Value) };
    }

    private static async Task<List<string?>> ErrorCodes(OASISHyperDrive router, ProviderType store, bool asynchronous)
    {
        var codes = new List<string?>();
        foreach (var request in ChainWrites(store))
            codes.Add((asynchronous ? await router.RouteRequestAsync<object>(request) : router.RouteRequest<object>(request)).ErrorCode);
        return codes;
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task OnlyAWizardOrTheNodeItselfWritesToAChainTheNodeDoesNotName(bool asynchronous)
    {
        var (router, chain, manager) = ChainNode(ProviderCategory.Blockchain);
        var id = Guid.NewGuid();
        try
        {
            // An ordinary user, and a signed-in request whose avatar was not established.
            foreach (var type in new AvatarType?[] { AvatarType.User, null })
            {
                Caller(id, type);
                var codes = await ErrorCodes(router, ProviderType.SolanaOASIS, asynchronous);
                // The avatar detail is an account record, which has the stricter rule of its own.
                codes[^1].Should().Be("AVATAR_CHAIN_STORE_NOT_NAMED_BY_NODE");
                codes.SkipLast(1).Should().AllBe(ChainWriteRefused);
            }
            chain.Invocations.Where(call => call.Method.Name.StartsWith("Save") || call.Method.Name.StartsWith("Delete"))
                .Should().BeEmpty();

            Caller(id, AvatarType.Wizard);
            (await ErrorCodes(router, ProviderType.SolanaOASIS, asynchronous)).Should().NotContain(ChainWriteRefused);
            Caller(null, null);
            (await ErrorCodes(router, ProviderType.SolanaOASIS, asynchronous)).Should().NotContain(ChainWriteRefused);

            // Delivering a paid order is the node's own work, even inside the buyer's request.
            Caller(id, AvatarType.User);
            using (OASISRequestContext.NodeWork())
                (await ErrorCodes(router, ProviderType.SolanaOASIS, asynchronous)).Should().NotContain(ChainWriteRefused);

            // A chain the node names is used as before.
            manager.PublishRoutingOverrides(new Core.Configuration.ProviderRoutingOverrides(
                replicationProviders: new[] { ProviderType.SolanaOASIS })).IsError.Should().BeFalse();
            Caller(id, AvatarType.User);
            (await ErrorCodes(router, ProviderType.SolanaOASIS, asynchronous)).Should().NotContain(ChainWriteRefused);
        }
        finally { Caller(null, null); }
    }

    [Theory]
    [InlineData(ProviderType.HoloOASIS, true, false)]
    [InlineData(ProviderType.EthereumOASIS, false, true)]
    public async Task ALocalStoreIsNotAChainWhateverElseItIs(ProviderType type, bool local, bool chain)
    {
        var store = new Mock<IOASISStorageProvider>();
        store.As<IOASISBlockchainStorageProvider>();
        if (local) store.As<IOASISLocalStorageProvider>();
        store.SetupAllProperties();
        store.Object.ProviderType = new EnumValue<ProviderType>(type);
        store.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.StorageAndNetwork);
        store.Object.IsProviderActivated = true;
        var manager = new ProviderManager(null, CreateDna(NextGenSoftware.OASIS.API.DNA.HyperDriveModes.V2)) { IsAutoFailOverEnabled = false };
        manager.RegisterProvider(store.Object);

        manager.IsChainOutsideNodeRouting(type).Should().Be(chain);
        var saved = Core.Configuration.AvatarHyperDriveSettings.Normalize(new Dictionary<string, object>
            { [Core.Configuration.AvatarHyperDriveSettings.AutoFailoverProviders] = type.ToString() },
            _ => true, manager.IsChainOutsideNodeRouting);
        saved.IsError.Should().Be(chain, saved.Message);

        try
        {
            Caller(Guid.NewGuid(), AvatarType.User);
            OASISRequestContext.AvatarRoutingOverrides = new Core.Configuration.ProviderRoutingOverrides(failoverProviders: new[] { type });
            manager.GetProviderAutoFailOverList().Any(x => x.Value == type).Should().Be(!chain);
            (await ErrorCodes(new OASISHyperDrive(manager), type, true)).Contains(ChainWriteRefused).Should().Be(chain);
        }
        finally { OASISRequestContext.AvatarRoutingOverrides = null; Caller(null, null); }
    }

    [Theory]
    [InlineData(ProviderCategory.Storage)]
    [InlineData(ProviderCategory.StorageAndNetwork)]
    public async Task StoresThatAreNotChainsAreNotAffected(ProviderCategory category)
    {
        var (router, _, _) = ChainNode(category);
        try
        {
            Caller(Guid.NewGuid(), AvatarType.User);
            (await ErrorCodes(router, ProviderType.SolanaOASIS, true)).Should().NotContain(ChainWriteRefused);
        }
        finally { Caller(null, null); }
    }
}
