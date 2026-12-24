using FluentAssertions;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

public sealed partial class HyperDriveProviderExecutionTests
{
    // A plan limits what a customer chooses; it never narrows the failover list the node's operator configured.
    [Fact]
    public async Task TheDefaultPlanStillFailsOverAlongTheOperatorsOwnList()
    {
        var dna=CreateDna(HyperDriveModes.V2);
        dna.OASIS.SubscriptionConfig.PlanType.Should().Be("Free","this is the default a node runs with");
        dna.OASIS.StorageProviders.AutoFailOverProviders="SQLLiteDBOASIS, MongoDBOASIS";
        var providers=new ProviderManager(null,dna){IsAutoFailOverEnabled=true,IsAutoLoadBalanceEnabled=false,IsAutoReplicationEnabled=false};
        var primary=CreateActiveProvider(ProviderType.SQLLiteDBOASIS,"plan-primary");
        var secondary=CreateActiveProvider(ProviderType.MongoDBOASIS,"plan-secondary");
        var id=Guid.NewGuid();
        foreach(var provider in new[]{primary,secondary})
        {
            provider.Setup(x=>x.ActivateProviderAsync()).ReturnsAsync(new OASISResult<bool>(true));
            providers.RegisterProvider(provider.Object).Should().BeTrue();
        }
        primary.Setup(x=>x.LoadHolonAsync(id,true,true,0,true,false,0))
            .ReturnsAsync(new OASISResult<IHolon>{IsError=true,Message="primary unavailable"});
        secondary.Setup(x=>x.LoadHolonAsync(id,true,true,0,true,false,0))
            .ReturnsAsync(new OASISResult<IHolon>(new Holon{Id=id,Name="from the second store"}));
        providers.SetAndActivateCurrentStorageProvider(primary.Object).IsError.Should().BeFalse();
        providers.SetAndReplaceAutoFailOverListForProviders(new[]{new EnumValue<ProviderType>(ProviderType.SQLLiteDBOASIS),
            new EnumValue<ProviderType>(ProviderType.MongoDBOASIS)}).IsError.Should().BeFalse();

        var result=await new OASISHyperDrive(providers).RouteRequestAsync<IHolon>(
            new StorageOperationRequest{Operation="LoadHolon",HolonId=id,PreferredProvider=ProviderType.SQLLiteDBOASIS});

        result.IsError.Should().BeFalse(result.Message);
        result.Result.Name.Should().Be("from the second store");
    }
}
