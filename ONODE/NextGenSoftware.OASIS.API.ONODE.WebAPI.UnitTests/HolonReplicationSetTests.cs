using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public sealed class HolonReplicationSetTests
{
    [Fact]
    public void ARequestMayAddAReplicationStoreButNeverRemoveOne()
    {
        var manager = new ProviderManager(null, new OASISDNA());
        manager.IsAutoReplicationEnabled = true;
        manager.SetAndReplaceAutoReplicationListForProviders(new List<EnumValue<ProviderType>>
            { new(ProviderType.MongoDBOASIS), new(ProviderType.SQLLiteDBOASIS) });
        try
        {
            OASISRequestContext.RequestRoutingOverrides = new ProviderRoutingOverrides(
                autoReplicationEnabled: false, replicationProviders: new[] { ProviderType.MongoDBOASIS });

            var queued = manager.GetQueuedReplicationProviders();

            Assert.Contains(ProviderType.MongoDBOASIS, queued);
            Assert.Contains(ProviderType.SQLLiteDBOASIS, queued);
        }
        finally { OASISRequestContext.RequestRoutingOverrides = null; }
    }
}
