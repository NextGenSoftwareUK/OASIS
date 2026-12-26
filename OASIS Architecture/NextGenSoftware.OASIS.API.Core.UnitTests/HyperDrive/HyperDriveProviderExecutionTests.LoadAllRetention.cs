using System.Runtime.CompilerServices;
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
/// LoadAllHolons hands its result to the caller and keeps nothing: a manager shared by many requests must not hold one
/// reader's list (cut to what that reader may see) or the whole store in memory, and must never change a result it has
/// already returned.
/// </summary>
public sealed partial class HyperDriveProviderExecutionTests
{
    [Theory]
    [InlineData(HyperDriveModes.Legacy, false)]
    [InlineData(HyperDriveModes.Legacy, true)]
    [InlineData(HyperDriveModes.V2, false)]
    [InlineData(HyperDriveModes.V2, true)]
    public void LoadAllHolonsKeepsNoReferenceToTheResultItReturned(string mode, bool systemRead)
    {
        var owner = Guid.NewGuid();
        var provider = CreateActiveProvider(ProviderType.SQLLiteDBOASIS, "load-all-retention");
        provider.CallBase = true;
        provider.Setup(value => value.ActivateProvider()).Returns(new OASISResult<bool>(true));
        provider.Setup(value => value.ActivateProviderAsync()).ReturnsAsync(new OASISResult<bool>(true));
        provider.Setup(value => value.LoadAllHolons(It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .Returns(() => new OASISResult<IEnumerable<IHolon>>(new IHolon[]
            {
                new Holon { Id = Guid.NewGuid(), Name = "owned", CreatedByAvatarId = owner },
                new Holon { Id = Guid.NewGuid(), Name = "public", CreatedByAvatarId = Guid.NewGuid(), IsPublic = true }
            }));
        var dna = CreateDna(mode);
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
        providers.RegisterProvider(provider.Object);
        Assert.False(providers.SetAndActivateCurrentStorageProvider(provider.Object).IsError);
        var manager = new HolonManager(null, dna, providers);

        var returned = LoadAllAndForget(manager, owner, systemRead);
        provider.Invocations.Clear(); // the mock records what it returned; only the manager is under test
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.False(returned.IsAlive, "The manager still holds the result of an earlier LoadAllHolons call.");
        GC.KeepAlive(manager);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference LoadAllAndForget(HolonManager manager, Guid reader, bool systemRead)
    {
        var result = manager.LoadAllHolons(avatarId: reader, includePublic: true, systemRead: systemRead);
        Assert.False(result.IsError, result.Message);
        Assert.NotEmpty(result.Result);
        return new WeakReference(result);
    }
}
