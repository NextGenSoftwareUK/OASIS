using FluentAssertions;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

public sealed partial class HyperDriveProviderExecutionTests
{
    // Main store MongoDB, copy SQLite, both in the node's replication set.
    private static (ProviderManager Providers, Mock<IOASISStorageProvider> Main, Mock<IOASISStorageProvider> Copy)
        CreateMainAndCopy(Guid avatarId, bool failover = false)
    {
        var dna = CreateDna(HyperDriveModes.V2);
        dna.OASIS.SubscriptionConfig.PlanType = "Gold";
        dna.OASIS.StorageProviders.AutoFailOverProviders = "MongoDBOASIS,SQLLiteDBOASIS";
        var providers = new ProviderManager(null, dna)
            { IsAutoFailOverEnabled = failover, IsAutoReplicationEnabled = true, IsAutoLoadBalanceEnabled = false };
        var main = CreateActiveProvider(ProviderType.MongoDBOASIS, "avatar-main");
        var copy = CreateActiveProvider(ProviderType.SQLLiteDBOASIS, "avatar-copy");
        foreach (var provider in new[] { main, copy })
        {
            provider.Setup(x => x.ActivateProvider()).Returns(new OASISResult<bool>(true));
            provider.Setup(x => x.ActivateProviderAsync()).ReturnsAsync(new OASISResult<bool>(true));
            providers.RegisterProvider(provider.Object).Should().BeTrue();
        }
        var set = new[] { new EnumValue<ProviderType>(ProviderType.MongoDBOASIS), new EnumValue<ProviderType>(ProviderType.SQLLiteDBOASIS) };
        providers.SetAndReplaceAutoFailOverListForProviders(set).IsError.Should().BeFalse();
        providers.SetAndReplaceAutoReplicationListForProviders(set).IsError.Should().BeFalse();
        var avatar = new Avatar { Id = avatarId };
        main.Setup(x => x.LoadAvatar(avatarId, 0)).Returns(() => new OASISResult<IAvatar>(avatar));
        main.Setup(x => x.LoadAvatarAsync(avatarId, 0)).ReturnsAsync(() => new OASISResult<IAvatar>(avatar));
        copy.Setup(x => x.LoadAvatar(avatarId, 0)).Returns(() => new OASISResult<IAvatar>(avatar));
        copy.Setup(x => x.LoadAvatarAsync(avatarId, 0)).ReturnsAsync(() => new OASISResult<IAvatar>(avatar));
        return (providers, main, copy);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AStorePrivateToThisHostConfirmsNoSession(bool replicationOn)
    {
        var (providers, _, copy) = CreateMainAndCopy(Guid.NewGuid());
        providers.IsAutoReplicationEnabled = replicationOn;
        copy.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.StorageLocalAndNetwork);
        providers.SetAndReplaceAutoFailOverListForProvidersForAvatarLogin(new[]
        {
            new EnumValue<ProviderType>(ProviderType.MongoDBOASIS),
            new EnumValue<ProviderType>(ProviderType.SQLLiteDBOASIS)
        }).IsError.Should().BeFalse();
        var manager = new AvatarManager(copy.Object, providers.OASISDNA, providers);
        var arguments = new object[] { null };

        typeof(AvatarManager).GetMethod("TryGetAdmittedSessionAuthorities",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(manager, arguments).Should().Be(true);

        ((ProviderType[])arguments[0]).Should().Equal(ProviderType.MongoDBOASIS);
    }

    [Theory]
    [InlineData("On", false)]
    [InlineData("Off", true)]
    public void ASaveLeavesTheMainStoreOnlyOnANodeThatDoesNotWaitForIt(string setting, bool mayFailOver)
    {
        var (providers, _, _) = CreateMainAndCopy(Guid.NewGuid());
        providers.OASISDNA.OASIS.OASISHyperDriveConfig.WaitForMainStore = setting;

        typeof(OASISHyperDrive).GetMethod("MayFailOver",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(new OASISHyperDrive(providers), new object[] { new SaveAvatarRequest() }).Should().Be(mayFailOver);
    }

    private static int AvatarReads(Mock<IOASISStorageProvider> provider)
        => provider.Invocations.Count(call => call.Method.Name is "LoadAvatar" or "LoadAvatarAsync");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AvatarRequestNamingACopyIsRefused(bool synchronous)
    {
        var id = Guid.NewGuid();
        var (providers, _, copy) = CreateMainAndCopy(id);
        providers.SetAndActivateCurrentStorageProvider(copy.Object).IsError.Should().BeFalse();
        var router = new OASISHyperDrive(providers);
        var request = new StorageOperationRequest
            { Operation = "LoadAvatar", AvatarId = id, PreferredProvider = ProviderType.SQLLiteDBOASIS };

        var result = synchronous ? router.RouteRequest<IAvatar>(request) : await router.RouteRequestAsync<IAvatar>(request);

        result.ErrorCode.Should().Be("HYPERDRIVE_REPLICA_REFUSED");
        result.Message.Should().Contain("never answers for avatars");
        AvatarReads(copy).Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AvatarRequestDoesNotFailOverToACopy(bool synchronous)
    {
        var id = Guid.NewGuid();
        var (providers, main, copy) = CreateMainAndCopy(id, failover: true);
        providers.SetAndActivateCurrentStorageProvider(main.Object).IsError.Should().BeFalse();
        var cause = new IOException("main store unavailable");
        var failure = new OASISResult<IAvatar> { IsError = true, Message = cause.Message, Exception = cause };
        main.Setup(x => x.LoadAvatar(id, 0)).Returns(failure);
        main.Setup(x => x.LoadAvatarAsync(id, 0)).ReturnsAsync(failure);
        var router = new OASISHyperDrive(providers);
        var request = new StorageOperationRequest
            { Operation = "LoadAvatar", AvatarId = id, PreferredProvider = ProviderType.MongoDBOASIS };

        var result = synchronous ? router.RouteRequest<IAvatar>(request) : await router.RouteRequestAsync<IAvatar>(request);

        result.IsError.Should().BeTrue();
        AvatarReads(copy).Should().Be(0);
    }

    [Fact]
    public async Task ReplicatingARequestSaysThatItDoesNotWriteToACopy()
    {
        var id = Guid.NewGuid();
        var (providers, main, copy) = CreateMainAndCopy(id);
        providers.SetAndActivateCurrentStorageProvider(main.Object).IsError.Should().BeFalse();
        var request = new StorageOperationRequest { Operation = "LoadAvatar", AvatarId = id };

        var result = await new OASISHyperDrive(providers).ReplicateRequestAsync<IAvatar>(request);

        result.Message.Should().Contain("does not write to a replica");
        AvatarReads(copy).Should().Be(0);
    }

    [Fact]
    public async Task SigningInIsNeverAnsweredFromACopy()
    {
        var id = Guid.NewGuid();
        var (providers, _, copy) = CreateMainAndCopy(id);
        providers.SetAndActivateCurrentStorageProvider(copy.Object).IsError.Should().BeFalse();
        var request = new StorageOperationRequest
            { Operation = "LoadAvatar", AvatarId = id, PreferredProvider = ProviderType.SQLLiteDBOASIS };

        using var signIn = AvatarSignInScope.Begin();
        var result = await new OASISHyperDrive(providers).RouteRequestAsync<IAvatar>(request);

        result.IsError.Should().BeTrue();
        AvatarReads(copy).Should().Be(0);
    }

    [Fact]
    public async Task AnAvatarManagerLeftOnACopyReadsTheMainStore()
    {
        var id = Guid.NewGuid();
        var (providers, main, copy) = CreateMainAndCopy(id);
        providers.SetAndActivateCurrentStorageProvider(copy.Object).IsError.Should().BeFalse();
        var manager = new AvatarManager(copy.Object, providers.OASISDNA, providers);

        var result = await manager.LoadAvatarAsync(id);

        result.IsError.Should().BeFalse(result.Message);
        AvatarReads(main).Should().Be(1);
        AvatarReads(copy).Should().Be(0);
    }

    [Theory]
    [InlineData(typeof(AvatarManager))]
    [InlineData(typeof(KarmaManager))]
    public void ManagersLeftOnACopyUseTheMainStoreUnlessTheCallerNamesOne(Type managerType)
    {
        var (providers, _, copy) = CreateMainAndCopy(Guid.NewGuid());
        providers.SetAndActivateCurrentStorageProvider(copy.Object).IsError.Should().BeFalse();
        object manager = managerType == typeof(AvatarManager)
            ? new AvatarManager(copy.Object, providers.OASISDNA, providers)
            : new KarmaManager(copy.Object, providers.OASISDNA, providers);
        var resolve = managerType.GetMethod("ResolveProviderType",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;

        resolve.Invoke(manager, new object[] { ProviderType.Default }).Should().Be(ProviderType.MongoDBOASIS);
        resolve.Invoke(manager, new object[] { ProviderType.SQLLiteDBOASIS }).Should().Be(ProviderType.SQLLiteDBOASIS);
    }
}
